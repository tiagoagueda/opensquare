using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The regional president (issue #1408) decides a proposal the ruleset leaves to the
    /// region (an approval <c>by = "region"</c>). Needs <c>region.opinion</c>; the game
    /// decides for the region at the deadline otherwise.
    /// </summary>
    public sealed class DecideAsRegionCommand : PoliticsCommand
    {
        public readonly int ProposalId;
        public readonly bool Approve;

        public DecideAsRegionCommand(int proposalId, bool approve)
        {
            ProposalId = proposalId;
            Approve = approve;
        }

        protected override string Act(PoliticsWorld w) => w.DecideAsRegion(ProposalId, Approve) ? null : Translations.Mark("Only the region decides this");
    }

    /// <summary>
    /// The regional president (issue #1408) gives the region's opinion on a proposal waiting
    /// for it (an approval with <c>region_opinion</c>). Needs <c>region.opinion</c>.
    /// </summary>
    public sealed class GiveRegionOpinionCommand : PoliticsCommand
    {
        public readonly int ProposalId;
        public readonly bool Support;

        public GiveRegionOpinionCommand(int proposalId, bool support)
        {
            ProposalId = proposalId;
            Support = support;
        }

        protected override string Act(PoliticsWorld w) => w.GiveRegionOpinion(ProposalId, Support) ? null : Translations.Mark("The region's opinion is not asked on this now");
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

            // TRANSLATORS: A notification title: the regional president offers the town co-funding (issue #1408)
            AgreementContext.Post(nowMs, Importance.Notable, Translations.T("The region offers co-funding"),
                // TRANSLATORS: A notification: the town signs the region's offer by proposing its terms. {0} is the terms; {1} is the months the offer stands
                Translations.T("It offers {0}. Propose the same terms within {1} months to sign them; see 'agreements'.", Agreements.Describe(Offered.Terms), AgreementBook.RegionOfferMonths));
        }
    }
}
