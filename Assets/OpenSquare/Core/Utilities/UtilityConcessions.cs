using System;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// The terms a ruleset offers a concessionaire taking over a municipal
    /// utility layer (issue #243), from its <c>concessions</c> table (see
    /// docs/RULESETS.md). A contract signed under them keeps them for its
    /// whole term, whatever the ruleset says later.
    /// </summary>
    public sealed class ConcessionTerms
    {
        /// <summary>How long a contract runs, years.</summary>
        public int TermYears = 25;

        /// <summary>Rent: the share of what the concessionaire bills its customers that it pays the municipality each month, basis points.</summary>
        public int RentBp = 500;

        /// <summary>Service standard: the least share of its connected customers it must keep served at the month's end, basis points.</summary>
        public int ServiceTargetBp = 9_500;

        /// <summary>Penalty for a month below the standard: a share of that month's billing, basis points.</summary>
        public int PenaltyBp = 1_000;

        /// <summary>
        /// What the municipality pays to take the layer back before the term
        /// ends: this share of the last month's billing for each month left,
        /// basis points (the operator's lost margin).
        /// </summary>
        public int CompensationBp = 1_000;

        /// <summary>Months in a row below the standard after which the concessionaire is in default: the city may end the contract without compensation, and it is not renewed. 0: never.</summary>
        public int DefaultMonths = 6;

        /// <summary>
        /// Whether a contract may be renewed at the end of its term, for another on the same
        /// terms (never in default). Renewing is the mayor's choice (<see cref="ConcessionContract.Renew"/>,
        /// decision 6 of M13): a contract not renewed lapses, and the layer returns to the municipality.
        /// </summary>
        public bool Renew = true;

        /// <summary>
        /// How long a project concession runs, years (M13 decision 6): the concessionaire
        /// builds one facility, runs it, and the city pays it back over this term.
        /// </summary>
        public int ProjectTermYears = 15;

        /// <summary>
        /// What a project concession costs the city on top of the building price, over the
        /// whole term, basis points (the concessionaire's financing, upkeep, staff and margin).
        /// </summary>
        public int ProjectMarginBp = 4_000;

        public ConcessionTerms Clone() => (ConcessionTerms)MemberwiseClone();
    }

    /// <summary>How well a played concessionaire keeps up a network it runs (issue #1412).</summary>
    public enum ConcessionUpkeep : byte
    {
        /// <summary>The upkeep the network needs: it stays, or slowly comes back, in good condition.</summary>
        Standard,

        /// <summary>Less than it needs: cheaper, and it wears out.</summary>
        Lean,

        /// <summary>More than it needs: dearer, and a worn network mends sooner.</summary>
        Thorough,
    }

    /// <summary>What a played concessionaire says about another term (issue #1412).</summary>
    public enum ConcessionStance : byte
    {
        /// <summary>Nothing: the town may renew.</summary>
        Open,

        /// <summary>It asks for another term.</summary>
        Asks,

        /// <summary>It will not take another term: the contract ends.</summary>
        Declines,
    }

    /// <summary>
    /// One concession contract in force: which layer (or which one facility of it, a
    /// project), its term and terms, and how it has gone. Saved.
    /// </summary>
    public struct ConcessionContract
    {
        public UtilityLayer Layer;

        /// <summary>
        /// A project concession (M13 decision 6): the persistent id of the one facility the
        /// concessionaire built and runs; 0 for a concession of the whole layer.
        /// </summary>
        public ulong Facility;

        /// <summary>A project: what the concessionaire paid to build it, cents.</summary>
        public long BuiltCents;

        /// <summary>A project: what the city pays the concessionaire each month of the term, cents.</summary>
        public long FeeCents;

        /// <summary>A project: fees paid since signed, cents.</summary>
        public long FeesPaidCents;

        /// <summary>A project: the concessionaire whose bid the mayor took (<see cref="ConcessionBids.BidderName"/>); 0 for none named.</summary>
        public int Bidder;

        /// <summary>The terms let it be renewed at the end (never a project).</summary>
        public bool RenewAllowed;

        /// <summary>Month the contract was signed (or last renewed), as <see cref="GameCalendar.MonthNumber"/>.</summary>
        public long SignedMonth;

        /// <summary>First month after the term (<see cref="GameCalendar.MonthNumber"/>): the contract ends when this month begins.</summary>
        public long EndsMonth;

        /// <summary>The month to settle next: rent and the service standard are settled when it is over.</summary>
        public long NextMonth;

        public int TermYears, RentBp, ServiceTargetBp, PenaltyBp, CompensationBp, DefaultMonths;

        /// <summary>The mayor chose to renew it at the end of the term; otherwise it lapses and the service returns to the city.</summary>
        public bool Renew;

        /// <summary>Times renewed.</summary>
        public int Renewals;

        /// <summary>Months in a row it was below the service standard.</summary>
        public int BreachMonths;

        /// <summary>What it billed its customers in the last month settled, cents.</summary>
        public long LastBillingCents;

        /// <summary>Its customers served at the last month settled, basis points.</summary>
        public int LastServedBp;

        /// <summary>How a layer's network is kept up (issue #1412): <see cref="ConcessionUpkeep.Standard"/> unless its company's player chose.</summary>
        public ConcessionUpkeep Upkeep;

        /// <summary>A layer's network's condition, basis points (10 000: good).</summary>
        public int ConditionBp;

        /// <summary>What its company's player says about another term (issue #1412).</summary>
        public ConcessionStance Stance;

        /// <summary>
        /// A project (issue #1412): won by a bidder that is not the game's utility company, against its player's own bid or
        /// while they made none. Its fee, its costs and what a buy-back pays are not the company's.
        /// </summary>
        public bool Outside;

        /// <summary>Rent and penalties paid to the municipality since signed, cents.</summary>
        public long RentPaidCents, PenaltiesPaidCents;

        /// <summary>Below the standard long enough that the city may end it without compensation.</summary>
        public readonly bool InDefault => DefaultMonths > 0 && BreachMonths >= DefaultMonths;

        /// <summary>A concession of one facility, not of the whole layer.</summary>
        public readonly bool IsProject => Facility != 0;

        /// <summary>The same contract: the same layer, and the same facility for a project.</summary>
        public readonly bool SameAs(in ConcessionContract other) => Layer == other.Layer && Facility == other.Facility;
    }

    /// <summary>What settling a month of a contract gave.</summary>
    public struct ConcessionMonth
    {
        public long BillingCents;
        public long RentCents;
        public long PenaltyCents;

        /// <summary>A project: the fee the city paid the concessionaire for the month.</summary>
        public long FeeCents;

        /// <summary>A project: the months settled (more than one when the clock jumped).</summary>
        public int Months;

        /// <summary>The term ends within a year from now, and the contract is not to be renewed: time to say.</summary>
        public bool YearLeft;

        /// <summary>It missed the service standard this month.</summary>
        public bool Breach;

        /// <summary>The term ended this month and the contract was renewed.</summary>
        public bool Renewed;

        /// <summary>The term ended this month and the layer (or the project's facility) goes back to the municipality.</summary>
        public bool Expired;
    }

    /// <summary>
    /// Concession contracts (issue #243): signing under a ruleset's terms,
    /// settling a month (rent, the service standard and its penalty),
    /// renewal (the mayor's choice) or return at the end of the term, and the
    /// compensation for taking a layer back early. A project concession (M13
    /// decision 6) covers one facility: the concessionaire builds and runs it,
    /// the city pays it a monthly fee and gets the facility at the end, or buys
    /// it back early. Integer arithmetic only, so every machine books the same.
    /// </summary>
    public static class UtilityConcessions
    {
        const int BasisPoints = 10_000;

        /// <summary>A contract for a layer, signed in the month of <paramref name="nowMs"/>. <paramref name="rentBp"/> overrides the terms' rent when 0 or more.</summary>
        public static ConcessionContract Sign(UtilityLayer layer, ConcessionTerms terms, long nowMs, int rentBp = -1)
        {
            terms ??= new ConcessionTerms();
            long month = GameCalendar.MonthNumber(nowMs);
            int years = Math.Max(1, terms.TermYears);
            return new ConcessionContract
            {
                Layer = layer,
                SignedMonth = month,
                EndsMonth = month + years * 12L,
                NextMonth = month,
                TermYears = years,
                RentBp = Clamp(rentBp >= 0 ? rentBp : terms.RentBp),
                ServiceTargetBp = Clamp(terms.ServiceTargetBp),
                PenaltyBp = Clamp(terms.PenaltyBp),
                CompensationBp = Clamp(terms.CompensationBp),
                DefaultMonths = Math.Max(0, terms.DefaultMonths),
                RenewAllowed = terms.Renew,
                Renew = false,   // it lapses unless the mayor renews it (M13 decision 6)
                LastServedBp = BasisPoints,
                ConditionBp = BasisPoints,
            };
        }

        /// <summary>
        /// A project concession (M13 decision 6), signed in the month of <paramref name="nowMs"/>:
        /// the concessionaire paid <paramref name="builtCents"/> to build facility
        /// <paramref name="facility"/> (a persistent id) and runs it; the city pays it a fee each
        /// month of the project term (<see cref="ProjectFee"/>), and the facility is the city's
        /// when the term ends. No rent, no service standard, no renewal.
        /// </summary>
        public static ConcessionContract SignProject(UtilityLayer layer, ulong facility, long builtCents, ConcessionTerms terms, long nowMs)
        {
            terms ??= new ConcessionTerms();
            return SignProject(layer, facility, builtCents, new ConcessionBid(0, terms.ProjectTermYears, terms.ProjectMarginBp), terms, nowMs);
        }

        /// <summary>
        /// A project concession on the terms of one concessionaire's <paramref name="bid"/> (its term and
        /// margin; <see cref="ConcessionBids"/>), the rest under <paramref name="terms"/> (the compensation
        /// for a buy-back).
        /// </summary>
        public static ConcessionContract SignProject(UtilityLayer layer, ulong facility, long builtCents, in ConcessionBid bid, ConcessionTerms terms, long nowMs)
        {
            terms ??= new ConcessionTerms();
            long month = GameCalendar.MonthNumber(nowMs);
            int years = Math.Max(1, bid.TermYears);
            long built = Math.Max(0, builtCents);
            return new ConcessionContract
            {
                Layer = layer,
                Facility = facility,
                Bidder = Math.Max(0, bid.Bidder),
                BuiltCents = built,
                FeeCents = ProjectFee(built, Math.Max(0, bid.MarginBp), years),
                SignedMonth = month,
                EndsMonth = month + years * 12L,
                NextMonth = month,
                TermYears = years,
                CompensationBp = Clamp(terms.CompensationBp),
                LastServedBp = BasisPoints,
                ConditionBp = BasisPoints,
            };
        }

        /// <summary>A project's monthly fee: what it cost to build and the margin, spread evenly over the term's months, cents.</summary>
        public static long ProjectFee(long builtCents, int marginBp, int termYears)
        {
            long months = Math.Max(1, termYears) * 12L;
            long whole = builtCents <= 0 ? 0 : builtCents + builtCents * Math.Max(0, marginBp) / BasisPoints;
            return (whole + months - 1) / months;
        }

        /// <summary>Whether the mayor may choose to renew the contract at the end: a layer's, whose terms allow it, not in default.</summary>
        public static bool MayRenew(in ConcessionContract c) => !c.IsProject && c.RenewAllowed && !c.InDefault;

        /// <summary>Whether it will be renewed at the end as things stand.</summary>
        public static bool WillRenew(in ConcessionContract c) => c.Renew && MayRenew(c) && c.Stance != ConcessionStance.Declines;

        // ---- a network's upkeep (issue #1412)

        /// <summary>Condition a month of lean upkeep takes off, and a month of standard and of thorough upkeep gives back, basis points.</summary>
        public const int LeanWearBp = 150, StandardMendBp = 50, ThoroughMendBp = 300;

        /// <summary>A neglected network gets no worse than this.</summary>
        public const int WorstConditionBp = 5_000;

        /// <summary>Below this condition faults interrupt customers.</summary>
        public const int FaultsBelowBp = 8_000;

        /// <summary>What a level of upkeep costs, of the network's standard upkeep, basis points.</summary>
        public static int UpkeepCostBp(ConcessionUpkeep level) => level switch
        {
            ConcessionUpkeep.Lean => 6_000,
            ConcessionUpkeep.Thorough => 15_000,
            _ => BasisPoints,
        };

        /// <summary>The condition a month later.</summary>
        public static int NextCondition(int conditionBp, ConcessionUpkeep level) => level switch
        {
            ConcessionUpkeep.Lean => Math.Min(conditionBp, Math.Max(WorstConditionBp, conditionBp - LeanWearBp)),
            ConcessionUpkeep.Thorough => Math.Min(BasisPoints, conditionBp + ThoroughMendBp),
            _ => Math.Min(BasisPoints, conditionBp + StandardMendBp),
        };

        /// <summary>The share of its customers a network in this condition serves without interruption, basis points: all from 80 %, half a point less for each point below.</summary>
        public static int UninterruptedBp(int conditionBp) =>
            conditionBp >= FaultsBelowBp ? BasisPoints : BasisPoints - (FaultsBelowBp - Math.Max(0, conditionBp)) / 2;

        static int Clamp(int bp) => Math.Max(0, Math.Min(BasisPoints, bp));

        /// <summary>Whole months left of the term at <paramref name="nowMs"/>, the current one included.</summary>
        public static long MonthsLeft(in ConcessionContract c, long nowMs) => Math.Max(0, c.EndsMonth - GameCalendar.MonthNumber(nowMs));

        /// <summary>
        /// What the municipality owes to buy the contract back at <paramref name="nowMs"/>. A
        /// layer's: the operator's lost margin for each month left, nothing when the
        /// concessionaire is in default. A project's: what it built for that the fees have not
        /// yet paid back (its share for the months left), and the terms' compensation on that.
        /// </summary>
        public static long Compensation(in ConcessionContract c, long nowMs)
        {
            long left = MonthsLeft(c, nowMs);
            if (c.IsProject)
            {
                long months = Math.Max(1, c.EndsMonth - c.SignedMonth);
                long unpaid = left >= months ? c.BuiltCents : c.BuiltCents / months * left + c.BuiltCents % months * left / months;
                return unpaid + Share(unpaid, c.CompensationBp);
            }

            return c.InDefault ? 0 : left * Share(c.LastBillingCents, c.CompensationBp);
        }

        /// <summary>The rent a layer's concessionaire paid for the last month settled, cents.</summary>
        public static long LastRentCents(in ConcessionContract c) => c.IsProject ? 0 : Share(c.LastBillingCents, c.RentBp);

        /// <summary>Whether the month of <paramref name="nowMs"/> is past the next one to settle.</summary>
        public static bool Due(in ConcessionContract c, long nowMs) => GameCalendar.MonthNumber(nowMs) > c.NextMonth;

        /// <summary>
        /// Settles the month that ended (or the months, when the clock jumped):
        /// rent on <paramref name="billingCents"/>, what the concessionaire
        /// billed in it; the service standard against <paramref name="servedBp"/>
        /// of its customers served; then the end of the term. Call when
        /// <see cref="Due"/>.
        /// </summary>
        public static ConcessionMonth Settle(ref ConcessionContract c, long billingCents, int servedBp, long nowMs)
        {
            if (c.IsProject) return SettleProject(ref c, nowMs);
            // A network its concessionaire let wear out interrupts customers (issue #1412).
            c.ConditionBp = NextCondition(c.ConditionBp, c.Upkeep);
            servedBp = (int)((long)servedBp * UninterruptedBp(c.ConditionBp) / BasisPoints);
            var m = new ConcessionMonth { BillingCents = Math.Max(0, billingCents) };
            m.RentCents = Share(m.BillingCents, c.RentBp);
            m.Breach = servedBp < c.ServiceTargetBp;
            m.PenaltyCents = m.Breach ? Share(m.BillingCents, c.PenaltyBp) : 0;
            c.BreachMonths = m.Breach ? c.BreachMonths + 1 : 0;
            c.LastBillingCents = m.BillingCents;
            c.LastServedBp = servedBp;
            c.RentPaidCents += m.RentCents;
            c.PenaltiesPaidCents += m.PenaltyCents;
            long before = c.NextMonth;
            c.NextMonth = Math.Max(c.NextMonth + 1, GameCalendar.MonthNumber(nowMs));
            m.YearLeft = !WillRenew(c) && YearLeftCrossed(c, before);

            if (c.NextMonth >= c.EndsMonth)
            {
                if (WillRenew(c))
                {
                    c.SignedMonth = c.EndsMonth;
                    c.EndsMonth += c.TermYears * 12L;
                    c.Renewals++;
                    c.Renew = false;   // the next term lapses too unless renewed again
                    c.Stance = ConcessionStance.Open;
                    m.Renewed = true;
                }
                else
                {
                    m.Expired = true;
                }
            }

            return m;
        }

        /// <summary>A project's month: the city pays the fee; at the end of the term the facility is the city's.</summary>
        static ConcessionMonth SettleProject(ref ConcessionContract c, long nowMs)
        {
            long before = c.NextMonth;
            long months = Math.Max(1, GameCalendar.MonthNumber(nowMs) - c.NextMonth);
            long due = Math.Min(months, Math.Max(0, c.EndsMonth - c.NextMonth));   // a clock that jumped settles every month it passed, never past the term
            var m = new ConcessionMonth { FeeCents = due * c.FeeCents, Months = (int)due };
            c.FeesPaidCents += m.FeeCents;
            c.NextMonth = Math.Max(c.NextMonth + 1, GameCalendar.MonthNumber(nowMs));
            m.YearLeft = YearLeftCrossed(c, before);
            m.Expired = c.NextMonth >= c.EndsMonth;
            return m;
        }

        /// <summary>Whether settling from <paramref name="before"/> passed the point a year before the end.</summary>
        static bool YearLeftCrossed(in ConcessionContract c, long before) =>
            c.EndsMonth - c.SignedMonth > 12 && before < c.EndsMonth - 12 && c.NextMonth >= c.EndsMonth - 12 && c.NextMonth < c.EndsMonth;

        /// <summary>A layer as the player knows it, in English marked for translation (the concessions tab, the notices).</summary>
        public static string LayerName(UtilityLayer layer) => layer switch
        {
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.PowerGeneration => Translations.Mark("Power stations"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.PowerTransmission => Translations.Mark("Power transmission"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.PowerHighVoltage => Translations.Mark("High-voltage grid"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.PowerMediumVoltage => Translations.Mark("Medium-voltage grid"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.PowerLowVoltage => Translations.Mark("Low-voltage grid"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.WaterSources => Translations.Mark("Water sources"),
            UtilityLayer.WaterBulk => Translations.Mark("Bulk water mains"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.WaterDistribution => Translations.Mark("Water supply"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.SewageCollection => Translations.Mark("Sewers"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.SewageTreatment => Translations.Mark("Sewage treatment"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.StormDrainage => Translations.Mark("Storm drains"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.GasTransmission => Translations.Mark("Gas transmission"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.GasDistribution => Translations.Mark("Gas supply"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.TelecomBackbone => Translations.Mark("Telecom backbone"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.TelecomAccess => Translations.Mark("Broadband"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.TelecomRadio => Translations.Mark("Mobile masts"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            UtilityLayer.HeatingProduction => Translations.Mark("Heating plants"),
            // TRANSLATORS: A name or label in the utility concessions. Short text: keep the translation short too
            _ => Translations.Mark("District heating"),
        };

        /// <summary>Share of customers served, basis points; all of them when it has none.</summary>
        public static int ServedBp(long served, long customers) =>
            customers <= 0 ? BasisPoints : (int)Math.Max(0, Math.Min(BasisPoints, served * BasisPoints / customers));

        static long Share(long cents, int bp) => cents <= 0 || bp <= 0 ? 0 : cents * bp / BasisPoints;
    }
}
