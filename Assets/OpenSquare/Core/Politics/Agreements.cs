using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Services;
using OpenSquare.Core.Territory;

namespace OpenSquare.Core.Politics
{
    /// <summary>What an agreement with a neighbour or the region is about (issue #336).</summary>
    public enum AgreementKind : byte
    {
        /// <summary>One side's landfill takes the other's waste, for a price a tonne.</summary>
        WasteDisposal = 0,

        /// <summary>The city's buses, trams and trains serve the neighbour too, which pays a share of what running them costs.</summary>
        SharedTransit = 1,

        /// <summary>One side's fire engines and ambulances cover the other's land, for a fee a month.</summary>
        EmergencyCover = 2,

        /// <summary>The neighbour pays a share of what the city builds of one kind (roads, transport...), up to a ceiling.</summary>
        CostSharing = 3,

        /// <summary>The region pays a share of what the city builds of one kind, up to a ceiling.</summary>
        RegionalFunding = 4,
    }

    /// <summary>Who gives the service: the city (the partner pays) or the partner (the city pays).</summary>
    public enum AgreementSide : byte
    {
        CityProvides = 0,
        PartnerProvides = 1,
    }

    /// <summary>How the partner answered a proposal.</summary>
    public enum NegotiationOutcome : byte
    {
        /// <summary>It signs on these terms (once the city's own approval is through).</summary>
        Accepted = 0,

        /// <summary>It names the terms it would sign instead (<see cref="NegotiationReply.Terms"/>).</summary>
        Countered = 1,

        /// <summary>The proposal cannot be: no such partner, out of range, already in force. No round is spent.</summary>
        Refused = 2,

        /// <summary>Too many rounds without a deal: the partner leaves the table for <see cref="AgreementBook.CooldownMonths"/>.</summary>
        BrokenOff = 3,

        /// <summary>
        /// The region's president (a player, issue #1408) answers it: the request waits in
        /// <see cref="AgreementBook.RegionAsks"/>, and the game answers for the region after
        /// <see cref="AgreementBook.RegionAnswerMonths"/>.
        /// </summary>
        Asked = 4,
    }

    /// <summary>
    /// The terms of an agreement (issue #336). Which fields count depends on
    /// <see cref="Kind"/>:
    /// <list type="bullet">
    /// <item><see cref="AgreementKind.WasteDisposal"/>: <see cref="Quantity"/> tonnes a month at <see cref="PriceCents"/> a tonne.</item>
    /// <item><see cref="AgreementKind.SharedTransit"/>: the partner pays <see cref="SharePermille"/> of the city's transit running costs.</item>
    /// <item><see cref="AgreementKind.EmergencyCover"/>: <see cref="PriceCents"/> a month.</item>
    /// <item><see cref="AgreementKind.CostSharing"/>, <see cref="AgreementKind.RegionalFunding"/>: the partner pays
    /// <see cref="SharePermille"/> of what the city spends on <see cref="Tag"/> construction, up to <see cref="Quantity"/> cents in all.</item>
    /// </list>
    /// </summary>
    public struct AgreementTerms
    {
        public AgreementKind Kind;

        /// <summary>The neighbour's number on the territory layer, or <see cref="AgreementBook.Region"/> (0) for the region.</summary>
        public byte Partner;

        public AgreementSide Side;

        /// <summary>Tonnes a month (waste) or the ceiling in cents (cost sharing, regional funding); 0 otherwise.</summary>
        public long Quantity;

        /// <summary>Cents a tonne (waste) or a month (emergency cover); 0 otherwise.</summary>
        public long PriceCents;

        /// <summary>The partner's share, thousandths (transit, cost sharing, regional funding); 0 otherwise.</summary>
        public int SharePermille;

        /// <summary>The construction the share is of (<see cref="Agreements.Tags"/>): cost sharing and regional funding only.</summary>
        public string Tag;

        /// <summary>The term, whole months (<see cref="Agreements.MinMonths"/> to <see cref="Agreements.MaxMonths"/>).</summary>
        public int Months;

        public bool SameAs(in AgreementTerms o) =>
            Kind == o.Kind && Partner == o.Partner && Side == o.Side && Quantity == o.Quantity && PriceCents == o.PriceCents &&
            SharePermille == o.SharePermille && (Tag ?? string.Empty) == (o.Tag ?? string.Empty) && Months == o.Months;
    }

    /// <summary>An agreement in force.</summary>
    public sealed class Agreement
    {
        public int Id;
        public AgreementTerms Terms;

        /// <summary>The calendar month it was signed in (<c>GameCalendar.MonthNumber</c>).</summary>
        public long StartMonth;

        /// <summary>What the partner has paid so far under a ceiling (cost sharing, regional funding), cents.</summary>
        public long PaidCents;

        /// <summary>What it brought in (positive) or cost (negative) in the last month settled, cents.</summary>
        public long LastMonthCents;

        public long EndMonth => StartMonth + Terms.Months;

        public bool ActiveIn(long month) => month >= StartMonth && month < EndMonth;
    }

    /// <summary>Who the city negotiates with: a summed neighbour, or the region.</summary>
    public struct AgreementPartner
    {
        public byte Number;

        /// <summary>Its name as the territory gives it (not translated); empty for invented maps and the region.</summary>
        public string Name;

        public int Population;

        /// <summary>A neighbour governed with the city (issue #305): its land is the city's own and needs no agreement.</summary>
        public bool Governed;

        public bool IsRegion => Number == AgreementBook.Region;
    }

    /// <summary>The partner's answer to a proposal.</summary>
    public struct NegotiationReply
    {
        public NegotiationOutcome Outcome;

        /// <summary>The accepted terms, or the partner's counter-proposal.</summary>
        public AgreementTerms Terms;

        /// <summary>Why it refused or broke off, English (to translate); null otherwise.</summary>
        public string Reason;

        /// <summary>The rounds spent in these talks so far.</summary>
        public int Round;
    }

    /// <summary>The town's request for regional co-funding, waiting for the regional president's answer (issue #1408).</summary>
    public sealed class RegionAsk
    {
        public int Id;
        public AgreementTerms Terms;

        /// <summary>The calendar month it was asked in.</summary>
        public long Month;
    }

    /// <summary>
    /// Co-funding the region grants or offers the town (issue #1408): the regional president's, or
    /// the game's answer for the region. The town signs it by proposing the same terms (they still
    /// go through its own approval) until <see cref="UntilMonth"/>.
    /// </summary>
    public sealed class RegionOffer
    {
        public int Id;
        public AgreementTerms Terms;
        public long UntilMonth;
    }

    /// <summary>Money an agreement moved in a month: positive to the city, negative from it.</summary>
    public struct AgreementPayment
    {
        public int AgreementId;

        /// <summary>The budget line ("agreement:waste"...).</summary>
        public string Line;

        public long Cents;
    }

    /// <summary>What of a month's construction the partners share in (issue #1786, <see cref="AgreementBook.Settle(long, IReadOnlyDictionary{string, long}, Func{byte, int}, FundedWorks)"/>).</summary>
    public sealed class FundedWorks
    {
        /// <summary>By construction tag, the cents the city did not pay itself: given back for what was undone, or covered by grants.</summary>
        public Func<string, long> NotTheCitys;

        /// <summary>By neighbour and construction tag, the cents of works that serve that neighbour.</summary>
        public Func<byte, string, long> Serving;

        /// <summary>
        /// The cents of a closed month's <paramref name="tag"/> construction a neighbour shares in, beyond the
        /// grants: the works where <paramref name="serves"/> says so, and those of unknown place, for which
        /// nobody can tell (reported without one, or only paid for).
        /// </summary>
        public static long ServingCents(BudgetMonth closed, IReadOnlyList<MonthWork> works, string tag, Func<float, float, bool> serves)
        {
            long cents = 0, reported = 0;
            foreach (MonthWork w in works)
            {
                if (w.Tag != tag) continue;
                reported += w.Cents;
                if (float.IsNaN(w.X) || float.IsNaN(w.Z) || serves(w.X, w.Z)) cents += w.Cents - w.GrantedCents;
            }

            closed.Expenses.TryGetValue("construction:" + tag, out long built);
            closed.Income.TryGetValue("refund:" + tag, out long back);
            return cents + Math.Max(0, built - back - reported);
        }
    }

    /// <summary>Talks under way with one partner about one kind of agreement.</summary>
    public sealed class AgreementTalks
    {
        public byte Partner;
        public AgreementKind Kind;
        public AgreementSide Side;

        /// <summary>Proposals the partner turned down so far.</summary>
        public int Round;

        /// <summary>The partner will not talk about this again before this month.</summary>
        public long CooldownUntil;

        /// <summary>The partner's last counter-proposal or approach, when <see cref="HasOffer"/>.</summary>
        public bool HasOffer;
        public AgreementTerms Offer;

        /// <summary>An approach the partner made itself (<see cref="AgreementBook.Approach"/>) stands until this month; 0 for a counter-proposal.</summary>
        public long OfferUntil;
    }

    /// <summary>
    /// The numbers and texts of agreements with the neighbours and the region
    /// (issue #336). Whole numbers only, so negotiations come out the same on
    /// every machine.
    /// </summary>
    public static class Agreements
    {
        /// <summary>Terms on offer, months.</summary>
        public const int MinMonths = 6, MaxMonths = 120;

        /// <summary>The ordinary price of landfilling a tonne of waste, cents (gate fee and landfill tax).</summary>
        public const long WasteGateFeeCents = 6_000;

        /// <summary>The ordinary fee for emergency cover, cents a month per resident covered.</summary>
        public const long CoverCentsPerResident = 10;

        /// <summary>The share of the city's transit running costs a neighbour ordinarily pays, and the most it ever pays, thousandths.</summary>
        public const int TransitSharePermille = 200, TransitMaxSharePermille = 500;

        /// <summary>The share of a kind of construction a neighbour ordinarily pays, and the most, thousandths.</summary>
        public const int CostSharePermille = 250, CostMaxSharePermille = 500;

        /// <summary>The most a neighbour pays into cost sharing in a calendar year, in all its agreements at once, cents per resident of its own.</summary>
        public const long CostCeilingCentsPerResident = 2_000;

        /// <summary>The share the region ordinarily co-funds, and the most, thousandths.</summary>
        public const int RegionalSharePermille = 400, RegionalMaxSharePermille = 600;

        /// <summary>The region's funds for the city in a calendar year, in all its agreements at once, cents per resident of the city.</summary>
        public const long RegionalCentsPerResident = 5_000;

        /// <summary>How much worse for the city a partner's opening is than the most it would give, thousandths of it.</summary>
        public const int OpeningGapPermille = 250;

        /// <summary>The construction a share can be of: the budget lines <c>construction:&lt;tag&gt;</c>.</summary>
        public static readonly string[] Tags = { "roads", "transport", "utilities", "services" };

        /// <summary>The budget lines whose spending is transit's running cost (BusService's operating and concession lines).</summary>
        public static readonly string[] TransitLines = { "transit:operations", "transit:concessions" };

        /// <summary>Whether the figure negotiated is a share (true) or a price (false).</summary>
        public static bool IsShare(AgreementKind kind) => kind == AgreementKind.SharedTransit || kind == AgreementKind.CostSharing || kind == AgreementKind.RegionalFunding;

        /// <summary>Whether the kind has a ceiling or a quantity in <see cref="AgreementTerms.Quantity"/>.</summary>
        public static bool HasQuantity(AgreementKind kind) => kind == AgreementKind.WasteDisposal || kind == AgreementKind.CostSharing || kind == AgreementKind.RegionalFunding;

        /// <summary>Whether the kind is of a share of construction (with a <see cref="AgreementTerms.Tag"/>).</summary>
        public static bool IsFunding(AgreementKind kind) => kind == AgreementKind.CostSharing || kind == AgreementKind.RegionalFunding;

        /// <summary>Whether only the city can provide this kind (the partner pays a share of what the city spends).</summary>
        public static bool CityOnly(AgreementKind kind) => kind == AgreementKind.SharedTransit || IsFunding(kind);

        /// <summary>The figure negotiated: the share for shares, else the price.</summary>
        public static long Figure(in AgreementTerms t) => IsShare(t.Kind) ? t.SharePermille : t.PriceCents;

        /// <summary>Whether more of the figure is better for the city: shares, and prices the partner pays.</summary>
        public static bool CityWantsMore(in AgreementTerms t) => IsShare(t.Kind) || t.Side == AgreementSide.CityProvides;

        public static AgreementTerms WithFigure(AgreementTerms t, long figure)
        {
            if (IsShare(t.Kind)) t.SharePermille = (int)Math.Max(0, Math.Min(1000, figure));
            else t.PriceCents = Math.Max(0, figure);
            return t;
        }

        /// <summary>Household waste of <paramref name="population"/> residents a month, tonnes (30 days of <see cref="WasteRules.ResidentGramsPerDay"/>).</summary>
        public static long WasteTonnesPerMonth(int population) => Math.Max(0, (long)population) * WasteRules.ResidentGramsPerDay * 30 / 1_000_000;

        /// <summary>The budget line of a kind: "agreement:waste", "agreement:transit"...</summary>
        public static string Line(AgreementKind kind)
        {
            switch (kind)
            {
                case AgreementKind.WasteDisposal: return "agreement:waste";
                case AgreementKind.SharedTransit: return "agreement:transit";
                case AgreementKind.EmergencyCover: return "agreement:emergency";
                case AgreementKind.CostSharing: return "agreement:cost_sharing";
                default: return "agreement:regional";
            }
        }

        /// <summary>The kind's name in English, for <see cref="Translations.T(string)"/>.</summary>
        public static string KindName(AgreementKind kind)
        {
            switch (kind)
            {
                // TRANSLATORS: A name or label in the agreements. Short text: keep the translation short too
                case AgreementKind.WasteDisposal: return Translations.Mark("waste disposal");
                case AgreementKind.SharedTransit: return Translations.Mark("shared public transport");
                // TRANSLATORS: A name or label in the agreements. Short text: keep the translation short too
                case AgreementKind.EmergencyCover: return Translations.Mark("emergency cover");
                // TRANSLATORS: A name or label in the agreements. Short text: keep the translation short too
                case AgreementKind.CostSharing: return Translations.Mark("cost sharing");
                // TRANSLATORS: A name or label in the agreements. Short text: keep the translation short too
                default: return Translations.Mark("regional co-funding");
            }
        }

        /// <summary>
        /// What the agreement is worth over its whole term, cents, for the
        /// ruleset's approval tiers: what the city pays or receives (waste,
        /// cover), the ceiling (cost sharing, regional funding); 0 for transit,
        /// whose worth follows the running costs.
        /// </summary>
        public static long ValueCents(in AgreementTerms t)
        {
            switch (t.Kind)
            {
                case AgreementKind.WasteDisposal: return Math.Max(0, t.Quantity) * Math.Max(0, t.PriceCents) * Math.Max(0, t.Months);
                case AgreementKind.EmergencyCover: return Math.Max(0, t.PriceCents) * Math.Max(0, t.Months);
                case AgreementKind.CostSharing:
                case AgreementKind.RegionalFunding: return Math.Max(0, t.Quantity);
                default: return 0;
            }
        }

        /// <summary>Whether the city pays under these terms (rather than being paid).</summary>
        public static bool CityPays(in AgreementTerms t) => !CityOnly(t.Kind) && t.Side == AgreementSide.PartnerProvides;

        /// <summary>The terms in the player's language: "takes 120 t of waste a month at €58.00 a tonne, for 24 months".</summary>
        public static string Describe(in AgreementTerms t)
        {
            string share = Setup.DisplayUnits.Number(t.SharePermille / 10.0, "0.#"); // the game's language, not the computer's
            switch (t.Kind)
            {
                case AgreementKind.WasteDisposal:
                    return t.Side == AgreementSide.CityProvides
                        // TRANSLATORS: A text in the agreements. {0} is a mass; {1} is the price per mass; {2} is the months
                        ? Translations.T("the city takes {0} of the partner's waste a month at {1}, for {2} months", Setup.DisplayUnits.Mass(t.Quantity), Setup.DisplayUnits.PricePerMass(t.PriceCents / 100.0), t.Months)
                        // TRANSLATORS: A text in the agreements. {0} is a mass; {1} is the price per mass; {2} is the months
                        : Translations.T("the partner takes {0} of the city's waste a month at {1}, for {2} months", Setup.DisplayUnits.Mass(t.Quantity), Setup.DisplayUnits.PricePerMass(t.PriceCents / 100.0), t.Months);
                case AgreementKind.SharedTransit:
                    // TRANSLATORS: A text in the agreements. {0} is the share; {1} is the months
                    return Translations.T("the city's public transport serves the partner, which pays {0} % of its running costs, for {1} months", share, t.Months);
                case AgreementKind.EmergencyCover:
                    return t.Side == AgreementSide.CityProvides
                        // TRANSLATORS: A text in the agreements. {0} is an amount of money; {1} is the months
                        ? Translations.T("the city's fire engines and ambulances cover the partner for {0} a month, for {1} months", MunicipalBudget.Money(t.PriceCents), t.Months)
                        // TRANSLATORS: A text in the agreements. {0} is an amount of money; {1} is the months
                        : Translations.T("the partner's fire engines and ambulances cover the city for {0} a month, for {1} months", MunicipalBudget.Money(t.PriceCents), t.Months);
                default:
                    // TRANSLATORS: A text in the agreements. {0} is the share; {1} is the t; {2} is an amount of money; {3} is the months
                    return Translations.T("the partner pays {0} % of the city's {1} construction, up to {2}, for {3} months",
                        share, Translations.T(TagName(t.Tag)), MunicipalBudget.Money(t.Quantity), t.Months);
            }
        }

        /// <summary>A construction tag's name in English, for <see cref="Translations.T(string)"/>.</summary>
        public static string TagName(string tag)
        {
            switch (tag)
            {
                // TRANSLATORS: A name or label in the agreements. Short text: keep the translation short too
                case "roads": return Translations.Mark("road");
                // TRANSLATORS: A name or label in the agreements. Short text: keep the translation short too
                case "transport": return Translations.Mark("transport");
                // TRANSLATORS: A name or label in the agreements. Short text: keep the translation short too
                case "utilities": return Translations.Mark("utility");
                // TRANSLATORS: A name or label in the agreements. Short text: keep the translation short too
                case "services": return Translations.Mark("public service");
                default: return tag ?? string.Empty;
            }
        }

        /// <summary>The partner with <paramref name="number"/> (0: the region), or false when there is none to make an agreement with.</summary>
        public static bool Partner(NeighbourSet neighbours, byte number, int cityPopulation, out AgreementPartner partner)
        {
            partner = default;
            if (number == AgreementBook.Region)
            {
                long all = Math.Max(0, cityPopulation) + (neighbours?.TotalPopulation ?? 0);
                partner = new AgreementPartner { Number = AgreementBook.Region, Name = string.Empty, Population = (int)Math.Min(int.MaxValue, all) };
                return true;
            }

            NeighbourMunicipality n = neighbours?.Find(number);
            if (n == null) return false;
            partner = new AgreementPartner { Number = n.Number, Name = n.Name ?? string.Empty, Population = n.Population, Governed = n.Governed };
            return !n.Governed;
        }

        /// <summary>Every summed neighbour, in number order: those that may approach the city.</summary>
        public static List<AgreementPartner> Neighbours(NeighbourSet neighbours)
        {
            var list = new List<AgreementPartner>();
            if (neighbours == null) return list;
            foreach (NeighbourMunicipality n in neighbours.Summed)
            {
                list.Add(new AgreementPartner { Number = n.Number, Name = n.Name ?? string.Empty, Population = n.Population });
            }

            return list;
        }

        /// <summary>
        /// The proposal for the city's own approval (decision kind
        /// <c>agreement</c>), tiered by <see cref="ValueCents"/>.
        /// <paramref name="partnerName"/> is the neighbour's name (not
        /// translated) or empty for the region. <paramref name="payload"/> is
        /// the command that signs once enacted.
        /// </summary>
        public static ProposalRequest Request(int sponsor, in AgreementTerms terms, string partnerName, object payload)
        {
            var city = new int[Topics.Count];
            bool pays = CityPays(terms);
            city[(int)Topic.Taxes] = pays ? -300 : 400;
            if (terms.Side == AgreementSide.PartnerProvides) city[(int)Topic.Services] = 600;
            if (terms.Kind == AgreementKind.WasteDisposal && terms.Side == AgreementSide.CityProvides) city[(int)Topic.Pollution] = -300;
            if (terms.Kind == AgreementKind.SharedTransit) city[(int)Topic.Commute] = 200;
            object partner = string.IsNullOrEmpty(partnerName)
                // TRANSLATORS: "the region": A text in the agreements. Short text: keep the translation short too | "neighbouring municipality {0}": A text in the agreements. {0} is a value
                ? (object)(terms.Partner == AgreementBook.Region ? new LocalText("the region") : new LocalText("neighbouring municipality {0}", terms.Partner))
                : partnerName;
            return new ProposalRequest
            {
                Kind = Decisions.Agreement,
                // TRANSLATORS: A heading in the agreements. {0} is a value; {1} is a value
                Title = "Agreement with {0}: {1}",
                TitleArgs = new object[] { partner, new LocalText(KindName(terms.Kind)) },
                CostCents = ValueCents(terms),
                SponsorParty = sponsor,
                Stance = new Ideology(pays ? -10 : 10, terms.Kind == AgreementKind.WasteDisposal && terms.Side == AgreementSide.CityProvides ? -20 : 0, 10, 0),
                CityImpactBp = city,
                Effect = new ProposalEffect
                {
                    Kind = Decisions.Agreement, Target = terms.Partner.ToString(System.Globalization.CultureInfo.InvariantCulture), Value = ValueCents(terms),
                },
                Matter = new ProposalMatter { Id = FormattableString.Invariant($"agreement:{terms.Partner}:{(int)terms.Kind}:{(int)terms.Side}:{terms.Tag}") },
                Payload = payload,
            };
        }
    }

    /// <summary>
    /// The agreements of the game being played with the neighbouring
    /// municipalities and the region (issue #336): those in force, the talks
    /// under way and how each partner feels about the city. Saved in
    /// <c>politics.agreements</c>.
    /// <para>Negotiation: each partner has a limit for each kind, the best
    /// terms for the city it would sign, from the ordinary price or share, its
    /// own lean (a draw from the game seed, -5 % to +5 %) and its relations
    /// with the city (each point above 50 is 0.2 % better). It opens
    /// <see cref="Agreements.OpeningGapPermille"/> worse than that. A proposal
    /// within the limit is accepted; otherwise the partner counters, a third
    /// of the way from its opening to its limit each round, its limit at the
    /// third; a fourth proposal it cannot take breaks the talks off for
    /// <see cref="CooldownMonths"/>.</para>
    /// <para>Relations, 0 to 100, start near 50 and move with what the city
    /// does: signing, serving a term to the end, ending one early, breaking
    /// talks off.</para>
    /// </summary>
    public sealed class AgreementBook
    {
        /// <summary>Layout of <see cref="Write"/>. 2 (issue #1408): the requests waiting for the region's president and the region's offers, at the end. 3 (issue #1786): what each partner has paid of the year's funds.</summary>
        public const int SaveVersion = 3;

        /// <summary>The partner number of the region (territory numbers of neighbours start at 2).</summary>
        public const byte Region = 0;

        /// <summary>Counter-proposals a partner makes before it breaks the talks off.</summary>
        public const int CounterRounds = 3;

        /// <summary>Months a partner stays away from the table after breaking talks off.</summary>
        public const int CooldownMonths = 6;

        /// <summary>How long an approach the partner made itself stands, months.</summary>
        public const int OfferMonths = 2;

        /// <summary>A partner approaches the city in a given year with this chance, basis points.</summary>
        public const int ApproachPerYearBp = 3_000;

        /// <summary>Relations change by these when the city signs, serves a term out, ends one early, or breaks talks off.</summary>
        public const int SignedRelations = 2, ServedRelations = 5, EndedEarlyRelations = -15, BrokenOffRelations = -3;

        /// <summary>What asking a neighbour for land, or to merge, does to relations, whatever its assembly answers (issue #1789).</summary>
        public const int AskedForLandRelations = -3;

        /// <summary>Each point of relations away from 50 makes the partner's limit this much better (or worse) for the city, thousandths.</summary>
        public const int PermillePerRelationsPoint = 2;

        /// <summary>How far each partner's own lean moves its limit, either way, thousandths.</summary>
        public const int LeanPermille = 50;

        /// <summary>Months the regional president has to answer a request before the game answers for the region (issue #1408).</summary>
        public const int RegionAnswerMonths = 2;

        /// <summary>Months an offer of the region's stands (issue #1408).</summary>
        public const int RegionOfferMonths = 6;

        readonly List<RegionAsk> m_RegionAsks = new List<RegionAsk>();
        readonly List<RegionOffer> m_RegionOffers = new List<RegionOffer>();

        readonly List<Agreement> m_Agreements = new List<Agreement>();
        readonly List<AgreementTalks> m_Talks = new List<AgreementTalks>();
        readonly SortedDictionary<byte, int> m_Relations = new SortedDictionary<byte, int>();

        // What each partner paid under ceilings in the calendar year m_FundYear, agreements ended since included (issue #1786).
        readonly SortedDictionary<byte, long> m_FundPaid = new SortedDictionary<byte, long>();
        long m_FundYear = long.MinValue;

        public AgreementBook(uint seed) => Seed = seed;

        /// <summary>The game seed the partners' leans are drawn from.</summary>
        public uint Seed { get; }

        public int NextId { get; private set; } = 1;

        /// <summary>The last calendar month whose payments were settled (<see cref="Settle"/>).</summary>
        public long SettledThrough { get; private set; } = long.MinValue;

        /// <summary>Changes with every agreement signed, ended or run out.</summary>
        public int Revision { get; private set; }

        /// <summary>Every agreement in force, in the order signed.</summary>
        public IReadOnlyList<Agreement> All => m_Agreements;

        /// <summary>Talks under way, cooling off, or approaches waiting for an answer.</summary>
        public IReadOnlyList<AgreementTalks> Talks => m_Talks;

        /// <summary>The town's requests for regional co-funding waiting for the regional president (issue #1408), oldest first.</summary>
        public IReadOnlyList<RegionAsk> RegionAsks => m_RegionAsks;

        /// <summary>What the region grants or offers the town and it has not signed yet (issue #1408), oldest first.</summary>
        public IReadOnlyList<RegionOffer> RegionOffers => m_RegionOffers;

        /// <summary>The numbers of requests and offers of the region (issue #1408): its own count, apart from the agreements'.</summary>
        public int NextRegionId { get; private set; } = 1;

        public Agreement Find(int id) => m_Agreements.Find(a => a.Id == id);

        /// <summary>Whether an agreement of <paramref name="kind"/> is in force with anyone in <paramref name="month"/> (for systems that act on it).</summary>
        public bool Any(AgreementKind kind, AgreementSide side, long month) =>
            m_Agreements.Exists(a => a.Terms.Kind == kind && a.Terms.Side == side && a.ActiveIn(month));

        /// <summary>Tonnes of the city's waste a month partners take under agreements in force in <paramref name="month"/> (and the partners' the city takes).</summary>
        public long WasteTonnes(AgreementSide side, long month)
        {
            long t = 0;
            foreach (Agreement a in m_Agreements)
            {
                if (a.Terms.Kind == AgreementKind.WasteDisposal && a.Terms.Side == side && a.ActiveIn(month)) t += a.Terms.Quantity;
            }

            return t;
        }

        // ---------- Relations ----------

        /// <summary>How the partner feels about the city, 0 to 100.</summary>
        public int Relations(byte partner) => m_Relations.TryGetValue(partner, out int r) ? r : StartingRelations(partner);

        /// <summary>Where relations start: 40 to 60, drawn from the seed.</summary>
        public int StartingRelations(byte partner) => 40 + PoliticsRandom.Range(PoliticsRandom.Hash(Seed, 0x4147_5245L, partner), 0, 21);

        public void ChangeRelations(byte partner, int by) => m_Relations[partner] = PMath.Clamp(Relations(partner) + by, 0, 100);

        /// <summary>
        /// The city asks a neighbour for land, or to merge (issue #1789): returns the relations its
        /// assembly answers by, and asking costs some, so that asking again and again wears it out.
        /// </summary>
        public int AskForLand(byte partner)
        {
            int before = Relations(partner);
            ChangeRelations(partner, AskedForLandRelations);
            return before;
        }

        // ---------- What a partner would sign ----------

        /// <summary>The partner's own lean for a kind and side, thousandths, -<see cref="LeanPermille"/> to +<see cref="LeanPermille"/> (positive: kinder to the city).</summary>
        public int Lean(byte partner, AgreementKind kind, AgreementSide side) =>
            PoliticsRandom.Range(PoliticsRandom.Hash(Seed, 0x4147_4C45L, partner, (long)kind, (long)side), -LeanPermille, LeanPermille + 1);

        /// <summary>How well disposed the partner is, thousandths: its lean plus its relations.</summary>
        public int Goodwill(byte partner, AgreementKind kind, AgreementSide side) =>
            Lean(partner, kind, side) + (Relations(partner) - 50) * PermillePerRelationsPoint;

        /// <summary>
        /// The most of <see cref="AgreementTerms.Quantity"/> the partner signs
        /// for: tonnes of waste a month (all its residents' waste when the city
        /// takes it, half as much as they make when it takes the city's), or
        /// what is left of the year's funds of a neighbour
        /// (<see cref="Agreements.CostCeilingCentsPerResident"/>) or the region
        /// (<see cref="Agreements.RegionalCentsPerResident"/>): less what it
        /// paid this calendar year, ended agreements too, and what those in
        /// force in <paramref name="month"/> may still pay (issue #1786).
        /// </summary>
        public long MaxQuantity(AgreementKind kind, AgreementSide side, in AgreementPartner partner, int cityPopulation, long month)
        {
            switch (kind)
            {
                case AgreementKind.WasteDisposal:
                    long own = Agreements.WasteTonnesPerMonth(partner.Population);
                    return side == AgreementSide.CityProvides ? own : own / 2;
                case AgreementKind.CostSharing:
                    return FundsLeft(kind, partner.Number, Math.Max(0, (long)partner.Population) * Agreements.CostCeilingCentsPerResident, month);
                case AgreementKind.RegionalFunding:
                    return FundsLeft(kind, Region, Math.Max(0, (long)cityPopulation) * Agreements.RegionalCentsPerResident, month);
                default:
                    return 0;
            }
        }

        long FundsLeft(AgreementKind kind, byte partner, long yearly, long month)
        {
            long left = yearly - FundPaidCents(partner, month);
            foreach (Agreement a in m_Agreements)
            {
                if (a.Terms.Kind == kind && a.Terms.Partner == partner && a.ActiveIn(month)) left -= Math.Max(0, a.Terms.Quantity - a.PaidCents);
            }

            return Math.Max(0, left);
        }

        /// <summary>What a partner has paid towards the city's construction in the calendar year of <paramref name="month"/>, cents.</summary>
        public long FundPaidCents(byte partner, long month) => month / 12 == m_FundYear && m_FundPaid.TryGetValue(partner, out long paid) ? paid : 0;

        /// <summary>The partner's limit: the figure (price or share) at its best for the city that it still signs.</summary>
        public long Limit(in AgreementTerms t, in AgreementPartner partner, int cityPopulation)
        {
            int goodwill = Goodwill(t.Partner, t.Kind, t.Side);
            switch (t.Kind)
            {
                case AgreementKind.WasteDisposal:
                    return t.Side == AgreementSide.CityProvides
                        ? Agreements.WasteGateFeeCents * (1000 + goodwill) / 1000   // the most it pays
                        : Agreements.WasteGateFeeCents * (1000 - goodwill) / 1000;  // the least it asks
                case AgreementKind.EmergencyCover:
                    long covered = t.Side == AgreementSide.CityProvides ? partner.Population : cityPopulation;
                    long fee = Math.Max(1, Math.Max(0, covered) * Agreements.CoverCentsPerResident);
                    return t.Side == AgreementSide.CityProvides ? fee * (1000 + goodwill) / 1000 : fee * (1000 - goodwill) / 1000;
                case AgreementKind.SharedTransit:
                    return PMath.Clamp(Agreements.TransitSharePermille + goodwill, 0, Agreements.TransitMaxSharePermille);
                case AgreementKind.CostSharing:
                    return PMath.Clamp(Agreements.CostSharePermille + goodwill, 0, Agreements.CostMaxSharePermille);
                default:
                    return PMath.Clamp(Agreements.RegionalSharePermille + goodwill, 0, Agreements.RegionalMaxSharePermille);
            }
        }

        /// <summary>The partner's first word: <see cref="Agreements.OpeningGapPermille"/> worse for the city than its limit.</summary>
        public long Opening(in AgreementTerms t, in AgreementPartner partner, int cityPopulation)
        {
            long limit = Limit(t, partner, cityPopulation);
            return Agreements.CityWantsMore(t)
                ? limit * (1000 - Agreements.OpeningGapPermille) / 1000
                : limit * (1000 + Agreements.OpeningGapPermille) / 1000;
        }

        /// <summary>
        /// Why terms cannot be agreed at all, English (to translate), or null.
        /// A quantity above what the partner signs for is not a reason: the
        /// partner counters with its most.
        /// </summary>
        public string Check(in AgreementTerms t, in AgreementPartner partner, long month)
        {
            if (partner.Number != t.Partner || partner.Governed) return Translations.Mark("There is no such partner to make an agreement with.");
            if (partner.IsRegion != (t.Kind == AgreementKind.RegionalFunding))
                return partner.IsRegion ? Translations.Mark("The region only co-funds what the city builds.") : Translations.Mark("Only the region co-funds what the city builds.");
            if (Agreements.CityOnly(t.Kind) && t.Side != AgreementSide.CityProvides) return Translations.Mark("Only the city can provide that.");
            if (t.Months < Agreements.MinMonths || t.Months > Agreements.MaxMonths) return Translations.Mark("An agreement runs for 6 to 120 months.");
            if (Agreements.HasQuantity(t.Kind) && t.Quantity <= 0) return Translations.Mark("An agreement needs an amount above nothing.");
            if (Agreements.Figure(t) <= 0) return Translations.Mark("An agreement needs a price or share above nothing.");
            if (Agreements.IsShare(t.Kind) && t.SharePermille > 1000) return Translations.Mark("A share is at most 100 %.");
            if (Agreements.IsFunding(t.Kind) && Array.IndexOf(Agreements.Tags, t.Tag) < 0) return Translations.Mark("Shares are of road, transport, utility or public service construction.");
            AgreementTerms terms = t;
            if (m_Agreements.Exists(a => a.ActiveIn(month) && a.Terms.Partner == terms.Partner && a.Terms.Kind == terms.Kind && a.Terms.Side == terms.Side &&
                                         (a.Terms.Tag ?? string.Empty) == (terms.Tag ?? string.Empty)))
            {
                return Translations.Mark("There is already such an agreement with that partner.");
            }

            AgreementTalks talks = TalksFor(t.Partner, t.Kind, t.Side);
            if (talks != null && month < talks.CooldownUntil) return Translations.Mark("The partner broke off these talks; it will not take them up again yet.");
            return null;
        }

        /// <summary>Whether the partner signs <paramref name="t"/> now: allowed, within its quantity and its limit.</summary>
        public bool WouldSign(in AgreementTerms t, in AgreementPartner partner, int cityPopulation, long month, bool regionPlayed = false) =>
            Check(t, partner, month) == null && Within(t, partner, cityPopulation, month, regionPlayed);

        // The region signs what it offered (issue #1408); while a player holds its office, nothing else.
        bool Within(in AgreementTerms t, in AgreementPartner partner, int cityPopulation, long month, bool regionPlayed = false)
        {
            if (t.Partner == Region && RegionOfferFor(t, month) != null) return t.Quantity <= MaxQuantity(t.Kind, t.Side, partner, cityPopulation, month);
            if (t.Partner == Region && regionPlayed) return false;
            if (Agreements.HasQuantity(t.Kind) && t.Quantity > MaxQuantity(t.Kind, t.Side, partner, cityPopulation, month)) return false;
            long limit = Limit(t, partner, cityPopulation);
            long figure = Agreements.Figure(t);
            return Agreements.CityWantsMore(t) ? figure <= limit : figure >= limit;
        }

        AgreementTalks TalksFor(byte partner, AgreementKind kind, AgreementSide side) =>
            m_Talks.Find(x => x.Partner == partner && x.Kind == kind && x.Side == side);

        AgreementTalks OpenTalks(byte partner, AgreementKind kind, AgreementSide side)
        {
            AgreementTalks talks = TalksFor(partner, kind, side);
            if (talks == null)
            {
                talks = new AgreementTalks { Partner = partner, Kind = kind, Side = side };
                m_Talks.Add(talks);
            }

            return talks;
        }

        /// <summary>
        /// The city proposes <paramref name="t"/> to <paramref name="partner"/>
        /// in <paramref name="month"/>, and the partner answers: accepts (sign
        /// with <see cref="Sign"/> once the city has approved it), counters,
        /// refuses (the terms cannot be; no round spent) or breaks off.
        /// With <paramref name="regionPlayed"/> (a player holds <c>region.funding</c>, issue #1408)
        /// the region signs only what it offered (<see cref="RegionOffers"/>); anything else is
        /// asked of its president (<see cref="NegotiationOutcome.Asked"/>, <see cref="RegionAsks"/>).
        /// </summary>
        public NegotiationReply Negotiate(AgreementTerms t, in AgreementPartner partner, int cityPopulation, long month, bool regionPlayed = false)
        {
            if (!Agreements.IsFunding(t.Kind)) t.Tag = null;
            if (!Agreements.HasQuantity(t.Kind)) t.Quantity = 0;
            if (!Agreements.IsShare(t.Kind)) t.SharePermille = 0;
            else t.PriceCents = 0;

            string reason = Check(t, partner, month);
            AgreementTalks talks = TalksFor(t.Partner, t.Kind, t.Side);
            if (reason != null) return new NegotiationReply { Outcome = NegotiationOutcome.Refused, Terms = t, Reason = reason, Round = talks?.Round ?? 0 };

            if (t.Partner == Region && RegionOfferFor(t, month) == null && regionPlayed)
            {
                AskRegion(t, month);
                return new NegotiationReply { Outcome = NegotiationOutcome.Asked, Terms = t };
            }

            if (Within(t, partner, cityPopulation, month, regionPlayed))
            {
                if (talks != null) m_Talks.Remove(talks);
                return new NegotiationReply { Outcome = NegotiationOutcome.Accepted, Terms = t };
            }

            talks = OpenTalks(t.Partner, t.Kind, t.Side);
            if (talks.OfferUntil != 0 && month >= talks.OfferUntil) talks.Round = 0;   // an old approach: talks start afresh
            talks.Round++;
            if (talks.Round > CounterRounds)
            {
                talks.Round = 0;
                talks.HasOffer = false;
                talks.OfferUntil = 0;
                talks.CooldownUntil = month + CooldownMonths;
                ChangeRelations(t.Partner, BrokenOffRelations);
                return new NegotiationReply
                {
                    Outcome = NegotiationOutcome.BrokenOff, Terms = t, Round = CounterRounds + 1,
                    Reason = Translations.Mark("The partner broke off the talks after too many proposals it could not accept."),
                };
            }

            AgreementTerms counter = t;
            long most = Agreements.HasQuantity(t.Kind) ? MaxQuantity(t.Kind, t.Side, partner, cityPopulation, month) : 0;
            if (Agreements.HasQuantity(t.Kind) && counter.Quantity > most) counter.Quantity = most;
            long limit = Limit(counter, partner, cityPopulation);
            long opening = Opening(counter, partner, cityPopulation);
            long figure = opening + (limit - opening) * talks.Round / CounterRounds;
            // Never worse for the city than what it asked: a proposal only too big is countered with the figure asked.
            long asked = Agreements.Figure(t);
            if (Agreements.CityWantsMore(t) ? asked <= limit : asked >= limit) figure = asked;
            counter = Agreements.WithFigure(counter, figure);
            talks.HasOffer = true;
            talks.Offer = counter;
            talks.OfferUntil = 0;
            return new NegotiationReply { Outcome = NegotiationOutcome.Countered, Terms = counter, Round = talks.Round };
        }

        /// <summary>
        /// Signs <paramref name="t"/> from <paramref name="month"/> if the
        /// partner still would (relations may have moved while the city's own
        /// approval was under way). Returns the agreement, or null with
        /// <paramref name="reason"/> (English, to translate).
        /// </summary>
        public Agreement Sign(AgreementTerms t, in AgreementPartner partner, int cityPopulation, long month, out string reason, bool regionPlayed = false)
        {
            reason = Check(t, partner, month);
            if (reason == null && !Within(t, partner, cityPopulation, month, regionPlayed)) reason = Translations.Mark("The partner no longer agrees to these terms.");
            if (reason != null) return null;
            var a = new Agreement { Id = NextId++, Terms = t, StartMonth = month };
            m_Agreements.Add(a);
            m_Talks.RemoveAll(x => x.Partner == t.Partner && x.Kind == t.Kind && x.Side == t.Side);
            if (t.Partner == Region)
            {
                // What the region offered or was asked for this kind of construction is settled (issue #1408).
                string tag = t.Tag ?? string.Empty;
                m_RegionOffers.RemoveAll(o => (o.Terms.Tag ?? string.Empty) == tag);
                m_RegionAsks.RemoveAll(x => (x.Terms.Tag ?? string.Empty) == tag);
            }

            ChangeRelations(t.Partner, SignedRelations);
            Revision++;
            return a;
        }

        /// <summary>The city ends an agreement before its term is over: the partner takes it badly. False when there is none with that id.</summary>
        public bool End(int id)
        {
            Agreement a = Find(id);
            if (a == null) return false;
            m_Agreements.Remove(a);
            ChangeRelations(a.Terms.Partner, EndedEarlyRelations);
            Revision++;
            return true;
        }

        /// <summary>
        /// Ends, with no harm to relations, the agreements and talks with
        /// neighbours that are gone (merged into the city, issue #337:
        /// <paramref name="exists"/> is false for their number); the region
        /// always stays. Returns the agreements ended.
        /// </summary>
        public List<Agreement> ForgetPartnersGone(Func<byte, bool> exists)
        {
            var gone = new List<Agreement>();
            if (exists == null) return gone;
            foreach (Agreement a in m_Agreements)
            {
                if (a.Terms.Partner != Region && !exists(a.Terms.Partner)) gone.Add(a);
            }

            foreach (Agreement a in gone)
            {
                m_Agreements.Remove(a);
                m_Relations.Remove(a.Terms.Partner);
            }

            m_Talks.RemoveAll(t => t.Partner != Region && !exists(t.Partner));
            if (gone.Count > 0) Revision++;
            return gone;
        }

        /// <summary>
        /// The money of <paramref name="month"/> (just closed): what each
        /// agreement in force then brought in or cost, from that month's budget
        /// lines <paramref name="expenses"/> for transit and construction
        /// shares. Partners together never pay more than all of a kind of
        /// construction; each pays up to its ceiling. A month already settled
        /// gives nothing.
        /// </summary>
        public List<AgreementPayment> Settle(long month, IReadOnlyDictionary<string, long> expenses) => Settle(month, expenses, null);

        /// <summary>
        /// As <see cref="Settle(long, IReadOnlyDictionary{string, long})"/>; with
        /// <paramref name="servedPermille"/>, a shared-transit partner pays its
        /// share of the running costs of the lines that serve it only
        /// (thousandths of the city's lines that reach it, issue #579), not of
        /// every line the city runs. <paramref name="works"/> says what
        /// construction the partners share in (null: all of it).
        /// </summary>
        public List<AgreementPayment> Settle(long month, IReadOnlyDictionary<string, long> expenses, Func<byte, int> servedPermille, FundedWorks works = null)
        {
            var paid = new List<AgreementPayment>();
            if (month <= SettledThrough) return paid;
            SettledThrough = month;
            var taken = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Agreement a in m_Agreements)
            {
                a.LastMonthCents = 0;
                if (!a.ActiveIn(month)) continue;
                AgreementTerms t = a.Terms;
                long cents;
                switch (t.Kind)
                {
                    case AgreementKind.WasteDisposal:
                        cents = t.Quantity * t.PriceCents;
                        if (t.Side == AgreementSide.PartnerProvides) cents = -cents;
                        break;
                    case AgreementKind.EmergencyCover:
                        cents = t.Side == AgreementSide.CityProvides ? t.PriceCents : -t.PriceCents;
                        break;
                    case AgreementKind.SharedTransit:
                        long running = 0;
                        foreach (string line in Agreements.TransitLines) running += Spent(expenses, line);
                        if (servedPermille != null) running = running * Math.Max(0, Math.Min(1000, servedPermille(t.Partner))) / 1000;
                        cents = running * Share(taken, "transit", t.SharePermille) / 1000;
                        break;
                    default:
                        // What the city paid itself: less what was given back and what grants cover (issue #1786).
                        long spent = Spent(expenses, "construction:" + t.Tag) - (works?.NotTheCitys?.Invoke(t.Tag) ?? 0);
                        if (t.Kind == AgreementKind.CostSharing) spent = Math.Min(spent, works?.Serving?.Invoke(t.Partner, t.Tag) ?? long.MaxValue);
                        cents = spent * Share(taken, t.Tag ?? string.Empty, t.SharePermille) / 1000;
                        // More given back than built: the partner has its share back of what it paid before.
                        cents = Math.Max(-a.PaidCents, Math.Min(cents, Math.Max(0, t.Quantity - a.PaidCents)));
                        a.PaidCents += cents;
                        NoteFund(t.Partner, month, cents);
                        break;
                }

                a.LastMonthCents = cents;
                if (cents != 0) paid.Add(new AgreementPayment { AgreementId = a.Id, Line = Agreements.Line(t.Kind), Cents = cents });
            }

            return paid;
        }

        void NoteFund(byte partner, long month, long cents)
        {
            if (cents == 0) return;
            if (month / 12 != m_FundYear)
            {
                m_FundYear = month / 12;
                m_FundPaid.Clear();
            }

            m_FundPaid.TryGetValue(partner, out long paid);
            m_FundPaid[partner] = Math.Max(0, paid + cents);
        }

        static long Spent(IReadOnlyDictionary<string, long> expenses, string line) =>
            expenses != null && expenses.TryGetValue(line, out long v) ? Math.Max(0, v) : 0;

        /// <summary>The share an agreement still gets of a pool others may have taken part of, thousandths.</summary>
        static int Share(Dictionary<string, int> taken, string pool, int share)
        {
            taken.TryGetValue(pool, out int t);
            int s = Math.Max(0, Math.Min(share, 1000 - t));
            taken[pool] = t + s;
            return s;
        }

        /// <summary>Ends the agreements whose term is over by <paramref name="month"/>, the partners glad of a term served; returns them.</summary>
        public List<Agreement> Expire(long month)
        {
            List<Agreement> over = m_Agreements.FindAll(a => month >= a.EndMonth);
            foreach (Agreement a in over)
            {
                m_Agreements.Remove(a);
                ChangeRelations(a.Terms.Partner, ServedRelations);
            }

            if (over.Count > 0) Revision++;
            return over;
        }

        /// <summary>
        /// Partners that come to the city themselves in <paramref name="month"/>:
        /// each neighbour, once in a year with chance <see cref="ApproachPerYearBp"/>
        /// and in a month drawn from the seed, proposes a kind it lacks at its
        /// opening terms for two years. The approach stands for
        /// <see cref="OfferMonths"/> (<see cref="AgreementTalks.OfferUntil"/>);
        /// the city accepts by proposing the same terms. Old approaches lapse.
        /// Returns the new ones.
        /// </summary>
        public List<AgreementTerms> Approach(long month, IEnumerable<AgreementPartner> partners, int cityPopulation)
        {
            m_Talks.RemoveAll(x => x.OfferUntil != 0 && month >= x.OfferUntil && x.CooldownUntil <= month);
            var made = new List<AgreementTerms>();
            if (partners == null) return made;
            long year = month / 12;
            int monthOfYear = (int)(month % 12);
            foreach (AgreementPartner p in partners)
            {
                if (p.IsRegion || p.Governed || p.Population <= 0) continue;
                ulong h = PoliticsRandom.Hash(Seed, 0x4147_4150L, p.Number, year);
                if ((int)(h % 12UL) != monthOfYear || PoliticsRandom.Bp(PoliticsRandom.Mix(h)) >= ApproachPerYearBp) continue;
                // What it asks for: one of the kinds it can have with a neighbour.
                AgreementKind kind;
                AgreementSide side;
                switch (PoliticsRandom.Range(PoliticsRandom.Mix(h ^ 0x5DEECE66DUL), 0, 4))
                {
                    case 0: kind = AgreementKind.WasteDisposal; side = AgreementSide.CityProvides; break;
                    case 1: kind = AgreementKind.EmergencyCover; side = AgreementSide.CityProvides; break;
                    case 2: kind = AgreementKind.SharedTransit; side = AgreementSide.CityProvides; break;
                    default: kind = AgreementKind.EmergencyCover; side = AgreementSide.PartnerProvides; break;
                }

                var t = new AgreementTerms { Kind = kind, Partner = p.Number, Side = side, Months = 24 };
                if (kind == AgreementKind.WasteDisposal)
                {
                    long most = MaxQuantity(kind, side, p, cityPopulation, month);
                    if (most <= 0) continue;
                    t.Quantity = Math.Max(1, most / 2);
                }

                t = Agreements.WithFigure(t, Opening(t, p, cityPopulation));
                if (Check(t, p, month) != null) continue;   // already in force, cooling off, or worth nothing
                AgreementTalks talks = TalksFor(p.Number, kind, side);
                if (talks != null && talks.HasOffer) continue;   // already talking
                talks = OpenTalks(p.Number, kind, side);
                talks.Round = 0;
                talks.HasOffer = true;
                talks.Offer = t;
                talks.OfferUntil = month + OfferMonths;
                made.Add(t);
            }

            return made;
        }

        // ---------- The region's president (issue #1408) ----------

        /// <summary>The region's offer standing in <paramref name="month"/> that is <paramref name="t"/>'s terms exactly, or null.</summary>
        public RegionOffer RegionOfferFor(in AgreementTerms t, long month)
        {
            foreach (RegionOffer o in m_RegionOffers)
            {
                if (month < o.UntilMonth && o.Terms.SameAs(t)) return o;
            }

            return null;
        }

        public RegionAsk FindRegionAsk(int id) => m_RegionAsks.Find(a => a.Id == id);

        public RegionOffer FindRegionOffer(int id) => m_RegionOffers.Find(o => o.Id == id);

        // The town's request waits for the president; the same terms asked again are the same request.
        RegionAsk AskRegion(in AgreementTerms t, long month)
        {
            foreach (RegionAsk existing in m_RegionAsks)
            {
                if (existing.Terms.SameAs(t)) return existing;
            }

            var ask = new RegionAsk { Id = NextRegionId++, Terms = t, Month = month };
            m_RegionAsks.Add(ask);
            Revision++;
            return ask;
        }

        /// <summary>
        /// Why the region cannot offer <paramref name="t"/>, English (to translate), or null:
        /// regional co-funding of a kind of construction, terms an agreement may have, a share
        /// no more than <see cref="Agreements.RegionalMaxSharePermille"/>, and no more than the
        /// region's funds left for the town (<see cref="MaxQuantity"/>).
        /// </summary>
        public string CheckRegionOffer(in AgreementTerms t, in AgreementPartner region, int cityPopulation, long month)
        {
            if (t.Kind != AgreementKind.RegionalFunding || t.Partner != Region) return Translations.Mark("The region offers co-funding of what the town builds.");
            string reason = Check(t, region, month);
            if (reason != null) return reason;
            if (t.SharePermille > Agreements.RegionalMaxSharePermille) return Translations.Mark("The region co-funds at most 60 % of a kind of construction.");
            if (t.Quantity > MaxQuantity(t.Kind, t.Side, region, cityPopulation, month)) return Translations.Mark("The region has not that much left for the town.");
            return null;
        }

        /// <summary>
        /// The region offers <paramref name="t"/> (issue #1408): its president's offer, or its
        /// answer to request <paramref name="answering"/> (which it settles). It stands for
        /// <see cref="RegionOfferMonths"/> and replaces an earlier offer for the same kind of
        /// construction. Null, with <paramref name="reason"/>, when it cannot be.
        /// </summary>
        public RegionOffer OfferFromRegion(AgreementTerms t, in AgreementPartner region, int cityPopulation, long month, out string reason, int answering = 0)
        {
            t.Side = AgreementSide.CityProvides;
            t.PriceCents = 0;
            reason = CheckRegionOffer(t, region, cityPopulation, month);
            if (reason != null) return null;
            string tag = t.Tag ?? string.Empty;
            m_RegionOffers.RemoveAll(o => (o.Terms.Tag ?? string.Empty) == tag);
            if (answering != 0) m_RegionAsks.RemoveAll(a => a.Id == answering);
            var offer = new RegionOffer { Id = NextRegionId++, Terms = t, UntilMonth = month + RegionOfferMonths };
            m_RegionOffers.Add(offer);
            Revision++;
            return offer;
        }

        /// <summary>
        /// The regional president answers request <paramref name="askId"/>: granted, it becomes
        /// the region's offer on the terms asked (the town signs it by proposing them again);
        /// refused, it is gone. False, with <paramref name="reason"/>, when there is no such
        /// request or the terms cannot be granted.
        /// </summary>
        public bool AnswerRegionAsk(int askId, bool grant, in AgreementPartner region, int cityPopulation, long month, out RegionOffer offer, out string reason)
        {
            offer = null;
            RegionAsk ask = FindRegionAsk(askId);
            if (ask == null)
            {
                reason = Translations.Mark("There is no such request to the region.");
                return false;
            }

            if (!grant)
            {
                m_RegionAsks.Remove(ask);
                Revision++;
                reason = null;
                return true;
            }

            offer = OfferFromRegion(ask.Terms, region, cityPopulation, month, out reason, ask.Id);
            return offer != null;
        }

        /// <summary>
        /// The game answers for the region (issue #1408) the requests whose president did not
        /// in time (<see cref="RegionAnswerMonths"/>), or every one while nobody holds the office
        /// (<paramref name="regionPlayed"/> false): the region grants what its formula would
        /// sign, else offers the most it would (its limit, its funds left); a request it can
        /// offer nothing for is refused. Offers past their month lapse. Returns each request
        /// answered with the offer made for it (null: refused).
        /// </summary>
        public List<(RegionAsk ask, RegionOffer offer)> AnswerForRegion(long month, bool regionPlayed, in AgreementPartner region, int cityPopulation)
        {
            int lapsed = m_RegionOffers.RemoveAll(o => month >= o.UntilMonth);
            var answered = new List<(RegionAsk, RegionOffer)>();
            foreach (RegionAsk ask in m_RegionAsks.ToArray())
            {
                if (regionPlayed && month < ask.Month + RegionAnswerMonths) continue;
                m_RegionAsks.Remove(ask);
                AgreementTerms t = ask.Terms;
                long most = MaxQuantity(t.Kind, t.Side, region, cityPopulation, month);
                long limit = Limit(t, region, cityPopulation);
                t.Quantity = Math.Min(t.Quantity, most);
                t.SharePermille = (int)Math.Min(t.SharePermille, limit);
                RegionOffer offer = t.Quantity > 0 && t.SharePermille > 0 ? OfferFromRegion(t, region, cityPopulation, month, out _) : null;
                answered.Add((ask, offer));
            }

            if (lapsed > 0 || answered.Count > 0) Revision++;
            return answered;
        }

        // ---------- Saving ----------

        public void Write(BinaryWriter w)
        {
            w.Write(Seed);
            w.Write(NextId);
            w.Write(SettledThrough);
            w.Write(m_Relations.Count);
            foreach (KeyValuePair<byte, int> r in m_Relations)
            {
                w.Write(r.Key);
                w.Write(r.Value);
            }

            w.Write(m_Agreements.Count);
            foreach (Agreement a in m_Agreements)
            {
                w.Write(a.Id);
                WriteTerms(w, a.Terms);
                w.Write(a.StartMonth);
                w.Write(a.PaidCents);
                w.Write(a.LastMonthCents);
            }

            w.Write(m_Talks.Count);
            foreach (AgreementTalks t in m_Talks)
            {
                w.Write(t.Partner);
                w.Write((byte)t.Kind);
                w.Write((byte)t.Side);
                w.Write(t.Round);
                w.Write(t.CooldownUntil);
                w.Write(t.HasOffer);
                if (t.HasOffer) WriteTerms(w, t.Offer);
                w.Write(t.OfferUntil);
            }

            // Layout 2 (issue #1408): the region's president's requests and offers.
            w.Write(NextRegionId);
            w.Write(m_RegionAsks.Count);
            foreach (RegionAsk a in m_RegionAsks)
            {
                w.Write(a.Id);
                WriteTerms(w, a.Terms);
                w.Write(a.Month);
            }

            w.Write(m_RegionOffers.Count);
            foreach (RegionOffer o in m_RegionOffers)
            {
                w.Write(o.Id);
                WriteTerms(w, o.Terms);
                w.Write(o.UntilMonth);
            }

            // Layout 3 (issue #1786): what each partner paid of this year's funds.
            w.Write(m_FundYear);
            w.Write(m_FundPaid.Count);
            foreach (KeyValuePair<byte, long> f in m_FundPaid)
            {
                w.Write(f.Key);
                w.Write(f.Value);
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote (layout <paramref name="version"/>).</summary>
        public static AgreementBook Read(BinaryReader r, int version = SaveVersion)
        {
            if (version > SaveVersion) throw new InvalidDataException("Agreements saved by a newer game (layout " + version + ").");
            var book = new AgreementBook(r.ReadUInt32()) { NextId = r.ReadInt32(), SettledThrough = r.ReadInt64() };
            int relations = r.ReadInt32();
            for (int i = 0; i < relations; i++) book.m_Relations[r.ReadByte()] = r.ReadInt32();
            int count = r.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                book.m_Agreements.Add(new Agreement
                {
                    Id = r.ReadInt32(), Terms = ReadTerms(r), StartMonth = r.ReadInt64(), PaidCents = r.ReadInt64(), LastMonthCents = r.ReadInt64(),
                });
            }

            int talks = r.ReadInt32();
            for (int i = 0; i < talks; i++)
            {
                var t = new AgreementTalks
                {
                    Partner = r.ReadByte(), Kind = (AgreementKind)r.ReadByte(), Side = (AgreementSide)r.ReadByte(), Round = r.ReadInt32(), CooldownUntil = r.ReadInt64(),
                };
                t.HasOffer = r.ReadBoolean();
                if (t.HasOffer) t.Offer = ReadTerms(r);
                t.OfferUntil = r.ReadInt64();
                book.m_Talks.Add(t);
            }

            if (version >= 2)
            {
                book.NextRegionId = r.ReadInt32();
                int asks = Saving.BoundedRead.Count(r, 4 + 8, what: "the region's requests");
                for (int i = 0; i < asks; i++) book.m_RegionAsks.Add(new RegionAsk { Id = r.ReadInt32(), Terms = ReadTerms(r), Month = r.ReadInt64() });
                int offers = Saving.BoundedRead.Count(r, 4 + 8, what: "the region's offers");
                for (int i = 0; i < offers; i++) book.m_RegionOffers.Add(new RegionOffer { Id = r.ReadInt32(), Terms = ReadTerms(r), UntilMonth = r.ReadInt64() });
            }

            if (version >= 3)
            {
                book.m_FundYear = r.ReadInt64();
                int funds = Saving.BoundedRead.Count(r, 1 + 8, what: "the partners' funds");
                for (int i = 0; i < funds; i++) book.m_FundPaid[r.ReadByte()] = r.ReadInt64();
            }

            return book;
        }

        public static void WriteTerms(BinaryWriter w, in AgreementTerms t)
        {
            w.Write((byte)t.Kind);
            w.Write(t.Partner);
            w.Write((byte)t.Side);
            w.Write(t.Quantity);
            w.Write(t.PriceCents);
            w.Write(t.SharePermille);
            w.Write(t.Tag ?? string.Empty);
            w.Write(t.Months);
        }

        public static AgreementTerms ReadTerms(BinaryReader r)
        {
            var t = new AgreementTerms
            {
                Kind = (AgreementKind)r.ReadByte(), Partner = r.ReadByte(), Side = (AgreementSide)r.ReadByte(),
                Quantity = r.ReadInt64(), PriceCents = r.ReadInt64(), SharePermille = r.ReadInt32(), Tag = r.ReadString(), Months = r.ReadInt32(),
            };
            if (t.Tag.Length == 0) t.Tag = null;
            return t;
        }
    }

    /// <summary>The agreements of the game being played (a new book for each map).</summary>
    public static class AgreementSession
    {
        static object s_Owner;
        static AgreementBook s_Book;

        /// <summary>The book of <paramref name="owner"/> (the open map), a new one drawn from <paramref name="seed"/> when the current belongs to another map.</summary>
        public static AgreementBook For(object owner, uint seed)
        {
            if (s_Book == null || !ReferenceEquals(s_Owner, owner)) Set(owner, new AgreementBook(seed));
            return s_Book;
        }

        /// <summary>The book if it belongs to <paramref name="owner"/>, else null.</summary>
        public static AgreementBook Of(object owner) => s_Book != null && ReferenceEquals(s_Owner, owner) ? s_Book : null;

        public static void Set(object owner, AgreementBook book)
        {
            s_Owner = owner;
            s_Book = book;
        }

        public static void Clear()
        {
            s_Owner = null;
            s_Book = null;
        }
    }
}
