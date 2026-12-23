using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>Refusals the regional president's commands share.</summary>
    static class RegionText
    {
        // TRANSLATORS: Why the region's grant to a town could not be set, or its say given there (issue #1409)
        public static readonly string NotAMember = Translations.Mark("That town is not one of the region's in this game.");
    }

    /// <summary>
    /// The regional president (issue #1408) decides a proposal the ruleset leaves to the
    /// region (an approval <c>by = "region"</c>). Needs <c>region.opinion</c>; the game
    /// decides for the region at the deadline otherwise.
    /// </summary>
    public sealed class DecideAsRegionCommand : PoliticsCommand
    {
        public readonly int ProposalId;
        public readonly bool Approve;

        /// <summary>The member town whose proposal it is (issue #1409), 0 for the main municipality.</summary>
        public readonly byte Town;

        public DecideAsRegionCommand(int proposalId, bool approve, byte town = 0)
        {
            ProposalId = proposalId;
            Approve = approve;
            Town = town;
        }

        protected override byte ActsIn => Town;

        protected override string Act(PoliticsWorld w) => !GovernanceSession.IsRegionMember(Town) ? RegionText.NotAMember
            : w.DecideAsRegion(ProposalId, Approve) ? null : Translations.Mark("Only the region decides this");
    }

    /// <summary>
    /// The regional president (issue #1408) gives the region's opinion on a proposal waiting
    /// for it (an approval with <c>region_opinion</c>). Needs <c>region.opinion</c>.
    /// </summary>
    public sealed class GiveRegionOpinionCommand : PoliticsCommand
    {
        public readonly int ProposalId;
        public readonly bool Support;

        /// <summary>The member town whose proposal it is (issue #1409), 0 for the main municipality.</summary>
        public readonly byte Town;

        public GiveRegionOpinionCommand(int proposalId, bool support, byte town = 0)
        {
            ProposalId = proposalId;
            Support = support;
            Town = town;
        }

        protected override byte ActsIn => Town;

        protected override string Act(PoliticsWorld w) => !GovernanceSession.IsRegionMember(Town) ? RegionText.NotAMember
            : w.GiveRegionOpinion(ProposalId, Support) ? null : Translations.Mark("The region's opinion is not asked on this now");
    }

    /// <summary>
    /// The regional president (issue #1408) answers the town's request for regional
    /// co-funding (<see cref="AgreementBook.RegionAsks"/>): granted, the terms become the
    /// region's offer, which the town signs by proposing them again (through its own
    /// approval); refused, the request is gone. Needs <c>region.funding</c>. Posted to the
    /// timeline.
    /// </summary>
    public sealed class AnswerRegionalFundingCommand : ISimCommand
    {
        public readonly int AskId;
        public readonly bool Grant;

        /// <summary>Why nothing changed, English (to translate), or null.</summary>
        public string Reason { get; private set; }

        public AnswerRegionalFundingCommand(int askId, bool grant)
        {
            AskId = askId;
            Grant = grant;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!AgreementContext.Find(entityManager, AgreementBook.Region, out AgreementBook book, out long nowMs, out int people, out AgreementPartner region, out string reason))
            {
                Reason = reason;
                return;
            }

            RegionAsk ask = book.FindRegionAsk(AskId);
            AgreementTerms asked = ask?.Terms ?? default;
            if (!book.AnswerRegionAsk(AskId, Grant, region, people, GameCalendar.MonthNumber(nowMs), out RegionOffer offer, out reason))
            {
                Reason = reason;
                // TRANSLATORS: A notification title: the regional president's answer to a request could not be given (issue #1408)
                AgreementContext.Post(nowMs, Importance.Info, Translations.T("No answer from the region"), Translations.T(reason));
                return;
            }

            GovernanceSession.Region?.Note(GovernanceSession.HomeMunicipality, offer != null ? RegionDeed.Granted : RegionDeed.Refused);   // its standing in the town (issue #1409)
            AgreementContext.Post(nowMs, Importance.Notable, offer != null
                    // TRANSLATORS: A notification title: the regional president granted the town's request for co-funding (issue #1408)
                    ? Translations.T("The region grants co-funding")
                    // TRANSLATORS: A notification title: the regional president refused the town's request for co-funding (issue #1408)
                    : Translations.T("The region refuses co-funding"),
                offer != null
                    // TRANSLATORS: A notification: the town signs the region's grant by proposing its terms. {0} is the terms; {1} is the months the offer stands
                    ? Translations.T("It offers {0}. Propose the same terms within {1} months to sign them; see 'agreements'.", Agreements.Describe(offer.Terms), AgreementBook.RegionOfferMonths)
                    : Agreements.Describe(asked) + ".");
        }
    }

    /// <summary>
    /// The regional president (issue #1408) offers the town co-funding of a kind of
    /// construction, of their own accord or as a counter to request <see cref="Answering"/>
    /// (0: none). It stands for <see cref="AgreementBook.RegionOfferMonths"/>; the town signs
    /// by proposing the same terms. Needs <c>region.funding</c>.
    /// </summary>
    public sealed class OfferRegionalFundingCommand : ISimCommand
    {
        public readonly AgreementTerms Terms;
        public readonly int Answering;

        public RegionOffer Offered { get; private set; }
        public string Reason { get; private set; }

        public OfferRegionalFundingCommand(AgreementTerms terms, int answering = 0)
        {
            Terms = terms;
            Answering = answering;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!AgreementContext.Find(entityManager, AgreementBook.Region, out AgreementBook book, out long nowMs, out int people, out AgreementPartner region, out string reason))
            {
                Reason = reason;
                return;
            }

            Offered = book.OfferFromRegion(Terms, region, people, GameCalendar.MonthNumber(nowMs), out reason, Answering);
            Reason = reason;
            if (Offered == null)
            {
                // TRANSLATORS: A notification title: the regional president's offer of co-funding could not be made (issue #1408)
                AgreementContext.Post(nowMs, Importance.Info, Translations.T("No offer from the region"), Translations.T(reason));
                return;
            }

            GovernanceSession.Region?.Note(GovernanceSession.HomeMunicipality, RegionDeed.Offered);   // its standing in the town (issue #1409)

            // TRANSLATORS: A notification title: the regional president offers the town co-funding (issue #1408)
            AgreementContext.Post(nowMs, Importance.Notable, Translations.T("The region offers co-funding"),
                // TRANSLATORS: A notification: the town signs the region's offer by proposing its terms. {0} is the terms; {1} is the months the offer stands
                Translations.T("It offers {0}. Propose the same terms within {1} months to sign them; see 'agreements'.", Agreements.Describe(Offered.Terms), AgreementBook.RegionOfferMonths));
        }
    }

    /// <summary>
    /// The regional president (issue #1409) sets the region's agreement with one member town: a
    /// grant of <see cref="MonthlyCents"/> a month for <see cref="Months"/> months, paid from the
    /// region's budget at each month's end while its funds last (<see cref="RegionGovernment.CloseMonth"/>);
    /// 0 ends it. <see cref="Town"/>: the town's number (0 or 1, the main municipality; a neighbour
    /// with a government of its own). Needs <c>region.funding</c>. Posted to the timeline.
    /// </summary>
    public sealed class SetRegionGrantCommand : ISimCommand, IValidatedCommand
    {
        public readonly byte Town;
        public readonly long MonthlyCents;
        public readonly int Months;

        /// <summary>Why nothing changed, English (to translate), or null.</summary>
        public string Reason { get; private set; }

        public SetRegionGrantCommand(byte town, long monthlyCents, int months)
        {
            Town = town;
            MonthlyCents = monthlyCents;
            Months = months;
        }

        public string Validate() =>
            MonthlyCents < 0 || MonthlyCents > RegionGovernment.MaxGrantMonthlyCents ? "grant out of range"
            : Months < 0 || Months > RegionGovernment.MaxGrantMonths ? "months out of range"
            : null;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            using EntityQuery q = entityManager.CreateEntityQuery(ComponentType.ReadOnly<OpenSquare.Core.SimClock>());
            long nowMs = q.TryGetSingleton(out OpenSquare.Core.SimClock clock) ? clock.CalendarMs : 0;
            byte town = Town == 0 ? GovernanceSession.HomeMunicipality : Town;
            RegionGovernment region = GovernanceSession.Region;
            if (region == null)
            {
                // TRANSLATORS: Why the region's grant to a town could not be set (issue #1409)
                Reason = Translations.Mark("There is no region to play in this game.");
            }
            else if (!GovernanceSession.IsRegionMember(town))
            {
                Reason = RegionText.NotAMember;
            }
            else
            {
                Reason = region.SetGrant(town, MonthlyCents, Months, GameCalendar.MonthNumber(nowMs));
            }

            if (Reason != null)
            {
                // TRANSLATORS: A notification title: the regional president's grant to a town could not be set (issue #1409)
                AgreementContext.Post(nowMs, Importance.Info, Translations.T("No grant from the region"), Translations.T(Reason));
                return;
            }

            AgreementContext.Post(nowMs, Importance.Notable, MonthlyCents > 0
                    // TRANSLATORS: A notification title: the regional president grants a town money each month (issue #1409)
                    ? Translations.T("The region grants a town")
                    // TRANSLATORS: A notification title: the regional president ends a town's grant (issue #1409)
                    : Translations.T("The region ends a grant"),
                MonthlyCents > 0
                    // TRANSLATORS: A notification: the region's grant to a town. {0} is the money a month; {1} is the months
                    ? Translations.T("{0} a month for {1} months, from the region's budget while its funds last.", OpenSquare.Core.Economy.MunicipalBudget.Money(MonthlyCents), Months)
                    // TRANSLATORS: A notification: the region's grant to a town has ended (issue #1409)
                    : Translations.T("Nothing more is paid from the region's budget."));
        }
    }
}
