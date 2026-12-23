using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;

namespace OpenSquare.Core.Advisors
{
    // The region's checks (issue #1408): what the regional president is asked for. Routed by
    // CoopRoles.FixersOf to whoever holds region.funding; nobody hears them while the game plays
    // the region (the readings are then empty).

    /// <summary>The town asked the region for co-funding and the regional president has not answered.</summary>
    public sealed class RegionFundingCheck : AdvisorCheck
    {
        public override string Id => "politics.region_funding";
        public override NotificationArea Area => NotificationArea.Politics;
        public override long CooldownTicks => AdvisorBoard.Minutes(20);

        public override bool Evaluate(AdvisorReadings r, out Advice advice)
        {
            advice = default;
            if (r.RegionAsksWaiting <= 0)
            {
                return false;
            }

            long months = r.RegionAskMonthsLeft;
            advice = new Advice(months <= 0 ? 2 : 1, Importance.Notable,
                // TRANSLATORS: An advisor's title for the regional president: the town's requests for co-funding wait (issue #1408). {0} is the count
                Translations.N(r.RegionAsksWaiting, "{0} request for co-funding", "{0} requests for co-funding"),
                // TRANSLATORS: An advisor's text for the regional president (issue #1408). {0} is the count of months
                Translations.N(months, "The town waits for the region's answer; in {0} month the game answers for you.",
                    "The town waits for the region's answer; in {0} months the game answers for you."),
                // TRANSLATORS: An advisor's fix for the regional president (issue #1408)
                Translations.T("Open the agreements in the politics panel and grant or refuse each request."));
            return true;
        }
    }
}
