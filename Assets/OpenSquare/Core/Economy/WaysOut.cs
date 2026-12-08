using System;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Economy
{
    /// <summary>A way out of "the city cannot afford it" (issue #882).</summary>
    [Flags]
    public enum WayOut : byte
    {
        None = 0,

        /// <summary>Borrow the shortfall from a bank (a vote first, where the rules want one).</summary>
        Borrow = 1,

        /// <summary>Ask the state to build what was drawn, as for the 400 kV grid (#608): the thing is one the state builds.</summary>
        AskState = 2,

        /// <summary>Ask the state to co-fund the town's projects of the thing's kind (a project tag the state co-funds).</summary>
        StateFunding = 4,

        /// <summary>Hand the thing's utility network to a concessionaire, which pays to build and run it (the rules allow one).</summary>
        Concession = 8,

        /// <summary>A concessionaire builds and runs just this facility, the city paying it a monthly fee over the project term (M13 decision 6).</summary>
        ProjectConcession = 16,
    }

    /// <summary>What decides which ways out of a refusal for money apply. Filled by the interface; plain data.</summary>
    public struct WayOutFacts
    {
        /// <summary>The price of what was refused, cents; 0 when it is not known.</summary>
        public long CostCents;

        public long BalanceCents;
        public long DebtCents;
        public long DebtLimitCents;

        /// <summary>Under the state's oversight after a bankruptcy: no new loans.</summary>
        public bool UnderOversight;

        /// <summary>This player's office may take loans.</summary>
        public bool MayBorrow;

        /// <summary>The tool holds something drawn that is the state's to build, not asked for yet (#608).</summary>
        public bool StateDraft;

        /// <summary>This player's office lobbies the state (a game with politics).</summary>
        public bool MayLobby;

        /// <summary>The project tag of what was refused, when the state co-funds that kind; null otherwise.</summary>
        public string FundingTag;

        /// <summary>A request for co-funding of <see cref="FundingTag"/> already waits for the state.</summary>
        public bool FundingAsked;

        /// <summary>What was refused belongs to a utility network the town runs itself and the rules let it hand to a concessionaire.</summary>
        public bool ConcessionAllowed;

        /// <summary>This player's office may change who runs a utility network.</summary>
        public bool MayHandOver;

        /// <summary>What was refused is one facility a concessionaire could build and run as a project (<c>ConcedeFacilityCommand.Refusal</c> has nothing against it).</summary>
        public bool ProjectConcessionAllowed;
    }

    /// <summary>
    /// The ways out of "the city cannot afford it" (issue #882): which apply to
    /// the thing refused, and the loan that would cover it. Only the ways that
    /// really apply are offered: a loan within the legal debt limit, the state
    /// where it builds or co-funds the thing, a concession where the rules have
    /// one for its network. Unity-free.
    /// </summary>
    public static class WaysOut
    {
        /// <summary>The loans the finances panel offers, cents (1, 5 and 20 million).</summary>
        public static readonly long[] LoanOffersCents = { 1_000_000_00L, 5_000_000_00L, 20_000_000_00L };

        /// <summary>A loan bigger than the offers is a whole number of these, cents (one million).</summary>
        public const long LoanStepCents = 1_000_000_00L;

        /// <summary>The share of the whole the city pays when it asks the state to co-fund (as the state page asks), basis points.</summary>
        public const int FundingCityShareBp = 3_000;

        /// <summary>A co-funding request asks for a whole number of these, cents (ten thousand).</summary>
        public const long FundingStepCents = 10_000_00L;

        /// <summary>The refusals that mean the money is short, in English (as the commands mark them).</summary>
        static readonly string[] s_MoneyRefusals =
        {
            Translations.Mark("The city cannot afford it."),
            Translations.Mark("The city cannot afford this road."),
            Translations.Mark("The city cannot afford to rebuild this road."),
            Translations.Mark("The city cannot afford this roundabout."),
            Translations.Mark("The city cannot afford this grid."),
            Translations.Mark("The city cannot afford this deck."),
            Translations.Mark("The city cannot afford to buy out the concession."),
        };

        /// <summary>
        /// Whether a refusal (English, or in the player's language) says the money is short. A new
        /// refusal in English that says "cannot afford" counts too, so a command added later is not missed.
        /// </summary>
        public static bool IsMoneyRefusal(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (string english in s_MoneyRefusals)
            {
                if (text == english || text == Translations.T(english)) return true;
            }

            return text.IndexOf("cannot afford", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>What is missing to pay <paramref name="costCents"/>, cents; 0 when it is not known or nothing is.</summary>
        public static long ShortfallCents(long costCents, long balanceCents) =>
            costCents <= 0 ? 0 : Math.Max(0, costCents - Math.Max(0, balanceCents));

        /// <summary>
        /// The loan that covers the shortfall: the smallest of the panel's offers that does, else the
        /// shortfall in whole millions; the smallest offer when the shortfall is not known. Never more than
        /// the room left under the debt limit: 0 when no loan within it covers the shortfall.
        /// </summary>
        public static long LoanCents(in WayOutFacts f)
        {
            long room = Math.Max(0, f.DebtLimitCents - Math.Max(0, f.DebtCents));
            long shortfall = ShortfallCents(f.CostCents, f.BalanceCents);
            long wanted = 0;
            foreach (long offer in LoanOffersCents)
            {
                if (offer >= shortfall)
                {
                    wanted = offer;
                    break;
                }
            }

            if (wanted == 0) wanted = (shortfall + LoanStepCents - 1) / LoanStepCents * LoanStepCents;
            if (wanted <= room) return wanted;

            // Less than the round sum fits: the room in whole millions, if that still covers it.
            long fits = room / LoanStepCents * LoanStepCents;
            return fits > 0 && fits >= shortfall ? fits : 0;
        }

        /// <summary>What to ask the state to pay when it co-funds: its share of the whole, in whole ten thousands; 0 when the price is not known.</summary>
        public static long FundingAskCents(long costCents)
        {
            if (costCents <= 0) return 0;
            long state = costCents * (10_000 - FundingCityShareBp) / 10_000;
            return Math.Max(FundingStepCents, (state + FundingStepCents - 1) / FundingStepCents * FundingStepCents);
        }

        /// <summary>The ways out that apply, in the order they are offered: borrow, the state, a concession of this project, of the whole network.</summary>
        public static WayOut For(in WayOutFacts f)
        {
            WayOut ways = WayOut.None;
            if (f.MayBorrow && !f.UnderOversight && LoanCents(f) > 0) ways |= WayOut.Borrow;
            if (f.StateDraft && f.MayLobby) ways |= WayOut.AskState;
            else if (f.MayLobby && !string.IsNullOrEmpty(f.FundingTag) && !f.FundingAsked && f.CostCents > 0) ways |= WayOut.StateFunding;
            if (f.ProjectConcessionAllowed && f.MayHandOver) ways |= WayOut.ProjectConcession;
            if (f.ConcessionAllowed && f.MayHandOver) ways |= WayOut.Concession;
            return ways;
        }
    }
}
