using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Advisors
{
    // The advisors of a company that runs car shuttles (issue #1414): late trains, queues at its terminals, traffic lost to
    // the ferry, and the busy season coming. The readings are of the last closed month (AdvisorGather.Shuttle), and empty
    // unless the local player's company runs a shuttle; CoopRoles.Hears gives them to whoever plays a company.

    /// <summary>The shuttle trains leave their terminals late, or not at all.</summary>
    public sealed class ShuttlePunctualityCheck : AdvisorCheck
    {
        /// <summary>Trains on time, basis points, below which there is advice, and below which it is more pressing.</summary>
        public const int LowBp = 8_500, SevereBp = 7_000;

        public override string Id => "transport.shuttle_punctuality";
        public override NotificationArea Area => NotificationArea.Transport;
        public override AdvisorCadence Cadence => AdvisorCadence.Monthly;
        public override long CooldownTicks => AdvisorBoard.Minutes(60);

        public override bool Evaluate(AdvisorReadings r, out Advice advice)
        {
            advice = default;
            if (!r.RunsShuttle || r.ShuttlePunctualityBp < 0 || r.ShuttlePunctualityBp >= LowBp) return false;
            advice = new Advice(r.ShuttlePunctualityBp < SevereBp ? 2 : 1, Importance.Notable,
                // TRANSLATORS: An advisor's title for the chief executive of a company that runs trains carrying cars and lorries between two terminals (issue #1414)
                Translations.T("Shuttle trains leave late"),
                // TRANSLATORS: An advisor's text for the chief executive of a car-shuttle company (issue #1414). {0} is a percentage
                Translations.T("Last month {0} of the trains due left their terminal on time.", DisplayUnits.Permille(r.ShuttlePunctualityBp / 10)),
                // TRANSLATORS: An advisor's fix for the chief executive of a car-shuttle company (issue #1414)
                Translations.T("Put another train on the line, or run them a little less often, so that each is back in time for its next departure."));
            return true;
        }
    }

    /// <summary>Vehicles wait long at the shuttle terminals, or find them full.</summary>
    public sealed class ShuttleQueueCheck : AdvisorCheck
    {
        /// <summary>Minutes from the check-in to driving on, on average, from which there is advice, and from which it is more pressing.</summary>
        public const int LongMinutes = 45, SevereMinutes = 90;

        public override string Id => "transport.shuttle_queue";
        public override NotificationArea Area => NotificationArea.Transport;
        public override AdvisorCadence Cadence => AdvisorCadence.Monthly;
        public override long CooldownTicks => AdvisorBoard.Minutes(30);

        public override bool Evaluate(AdvisorReadings r, out Advice advice)
        {
            advice = default;
            if (!r.RunsShuttle || (r.ShuttleWaitMinutes < LongMinutes && r.ShuttleTurnedAway <= 0)) return false;
            // TRANSLATORS: An advisor's text for the chief executive of a car-shuttle company (issue #1414). {0} is a count of minutes
            string body = Translations.T("Last month vehicles waited {0} minutes on average between the check-in and the train.", DisplayUnits.Count(System.Math.Max(0, r.ShuttleWaitMinutes)));
            if (r.ShuttleTurnedAway > 0)
            {
                // TRANSLATORS: An advisor's text for the chief executive of a car-shuttle company (issue #1414), after a sentence about the wait. {0} is a number of vehicles
                body += " " + Translations.T("The lanes were full for {0} more, which turned back.", DisplayUnits.Count(r.ShuttleTurnedAway));
            }

            advice = new Advice(r.ShuttleTurnedAway > 0 || r.ShuttleWaitMinutes >= SevereMinutes ? 2 : 1, Importance.Notable,
                // TRANSLATORS: An advisor's title for the chief executive of a car-shuttle company (issue #1414)
                Translations.T("Long queues at the shuttle terminals"),
                body,
                // TRANSLATORS: An advisor's fix for the chief executive of a car-shuttle company (issue #1414)
                Translations.T("Run the shuttles more often, with more trains if they are all out, or raise the fares of the peak season."));
            return true;
        }
    }

    /// <summary>The ferry takes more of the through traffic than it did.</summary>
    public sealed class ShuttleShareCheck : AdvisorCheck
    {
        /// <summary>A fall of this many basis points of the through traffic in a month is worth telling.</summary>
        public const int FallBp = 500;

        public override string Id => "transport.shuttle_share";
        public override NotificationArea Area => NotificationArea.Transport;
        public override AdvisorCadence Cadence => AdvisorCadence.Monthly;
        public override long CooldownTicks => AdvisorBoard.Minutes(60);

        public override bool Evaluate(AdvisorReadings r, out Advice advice)
        {
            advice = default;
            if (!r.RunsShuttle || r.ShuttleShareBp < 0 || r.ShuttleShareBeforeBp < 0 || r.ShuttleShareBeforeBp - r.ShuttleShareBp < FallBp) return false;
            advice = new Advice(r.ShuttleShareBp * 2 < r.ShuttleShareBeforeBp ? 2 : 1, Importance.Notable,
                // TRANSLATORS: An advisor's title for the chief executive of a car-shuttle company (issue #1414)
                Translations.T("The ferry is taking your traffic"),
                // TRANSLATORS: An advisor's text for the chief executive of a car-shuttle company (issue #1414). {0} and {1} are percentages
                Translations.T("The shuttles carried {0} of the vehicles that crossed last month, against {1} the month before.",
                    DisplayUnits.Permille(r.ShuttleShareBp / 10), DisplayUnits.Permille(r.ShuttleShareBeforeBp / 10)),
                // TRANSLATORS: An advisor's fix for the chief executive of a car-shuttle company (issue #1414)
                Translations.T("Look at the fares on the terminal's card, and at the queues: a dear crossing and a long wait both send vehicles to the ferry."));
            return true;
        }
    }

    /// <summary>Next month brings many more cars than this one: time to add trains.</summary>
    public sealed class ShuttlePeakCheck : AdvisorCheck
    {
        /// <summary>Next month's cars, thousandths of this month's, from which there is advice.</summary>
        public const int RisePermille = 1_150;

        public override string Id => "transport.shuttle_peak";
        public override NotificationArea Area => NotificationArea.Transport;
        public override AdvisorCadence Cadence => AdvisorCadence.Monthly;
        public override long CooldownTicks => AdvisorBoard.Minutes(30);

        public override bool Evaluate(AdvisorReadings r, out Advice advice)
        {
            advice = default;
            if (!r.RunsShuttle || r.ShuttleNextMonthPermille < RisePermille) return false;
            advice = new Advice(1, Importance.Notable,
                // TRANSLATORS: An advisor's title for the chief executive of a car-shuttle company (issue #1414)
                Translations.T("More cars will cross next month"),
                // TRANSLATORS: An advisor's text for the chief executive of a car-shuttle company (issue #1414). {0} is a percentage
                Translations.T("At this time of year next month brings about {0} more cars a day than this one.", DisplayUnits.Permille(r.ShuttleNextMonthPermille - 1_000)),
                // TRANSLATORS: An advisor's fix for the chief executive of a car-shuttle company (issue #1414)
                Translations.T("Order trains now, plan more departures and set the fares of the peak season before the queues build up."));
            return true;
        }
    }
}
