using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Advisors
{
    // The company's advisors (issue #1411): what a company's chief executive is told about its books, its punctuality
    // and its share of the town's riders. The readings are the local player's company's (AdvisorGather.Company), so they
    // are empty, and nothing is said, for someone who plays no company; CoopRoles.Hears gives them to whoever plays one.

    /// <summary>The company lost money last month, or is overdrawn and heading for insolvency: by the months left, or by how near its debt limit it is.</summary>
    public sealed class CompanyProfitCheck : AdvisorCheck
    {
        /// <summary>Whether the company owes three quarters or more of its debt limit: past it, it is insolvent at once.</summary>
        public static bool NearDebtLimit(AdvisorReadings r) =>
            r.CompanyCashCents < 0 && -r.CompanyCashCents >= r.CompanyDebtLimitCents - r.CompanyDebtLimitCents / 4;

        public override string Id => "finance.company_profit";
        public override NotificationArea Area => NotificationArea.Finance;
        public override AdvisorCadence Cadence => AdvisorCadence.Monthly;
        public override long CooldownTicks => AdvisorBoard.Minutes(30);

        public override bool Evaluate(AdvisorReadings r, out Advice advice)
        {
            advice = default;
            if (r.CompanyName == null || !r.CompanyHasMonth)
            {
                return false;
            }

            bool near = !r.CompanyTownCovers && NearDebtLimit(r);
            if (r.CompanyOverdrawnMonths > 0 || near)
            {
                // Overdrawn at a month's end (months counting), or deep in debt already this month (the limit nearing).
                bool last = r.CompanyOverdrawnMonths > 0 && r.CompanyMonthsToInsolvency <= 0;
                int months = r.CompanyOverdrawnMonths > 0 ? r.CompanyMonthsToInsolvency + 1 : Core.Politics.CompanyAccounts.GraceMonths + 1;
                advice = new Advice(last || near ? 3 : 2, last || near ? Importance.Critical : Importance.Warning,
                    // TRANSLATORS: An advisor's title for a company's chief executive (issue #1411). {0} is the company's name (a proper name)
                    Translations.T("{0} is overdrawn", r.CompanyName),
                    last
                        // TRANSLATORS: An advisor's text for a company's chief executive (issue #1411). {0} and {1} are amounts of money
                        ? Translations.T("The company owes {0} of the {1} it may owe. If it is still overdrawn at the end of this month, or owes more than {1}, it is insolvent, and the town takes over its lines and networks.",
                            MunicipalBudget.Money(-r.CompanyCashCents), MunicipalBudget.Money(r.CompanyDebtLimitCents))
                        // TRANSLATORS: An advisor's text for a company's chief executive (issue #1411). {0} and {1} are amounts of money; {2} is a count of months
                        : Translations.T("The company owes {0} of the {1} it may owe. It has {2} months to get back in credit, and owing more than {1} at a month's end makes it insolvent at once.",
                            MunicipalBudget.Money(-r.CompanyCashCents), MunicipalBudget.Money(r.CompanyDebtLimitCents),
                            DisplayUnits.Count(months)),
                    // TRANSLATORS: An advisor's fix for a company's chief executive (issue #1411)
                    Translations.T("Run fewer vehicles on the emptiest lines, keep the old fleet a while longer and buy nothing until the cash is back."));
                return true;
            }

            if (r.CompanyLastMonthCents >= 0)
            {
                return false;
            }

            advice = new Advice(1, Importance.Notable,
                // TRANSLATORS: An advisor's title for a company's chief executive (issue #1411). {0} is the company's name (a proper name)
                Translations.T("{0} lost money last month", r.CompanyName),
                r.CompanyTownCovers
                    // TRANSLATORS: An advisor's text for the head of the town's own company (issue #1411). {0} is an amount of money
                    ? Translations.T("The town paid {0} to cover the company's loss.", MunicipalBudget.Money(-r.CompanyLastMonthCents))
                    // TRANSLATORS: An advisor's text for a company's chief executive (issue #1411). {0} is an amount of money; {1} is an amount of money
                    : Translations.T("It spent {0} more than it earned; {1} is left in hand.", MunicipalBudget.Money(-r.CompanyLastMonthCents), MunicipalBudget.Money(r.CompanyCashCents)),
                // TRANSLATORS: An advisor's fix for a company's chief executive (issue #1411)
                Translations.T("Open the company's books in the politics panel: see which costs grew, and run the lines that pay their way more often."));
            return true;
        }
    }

    /// <summary>The company's vehicles keep their headways badly: riders wait much longer than the timetable promises.</summary>
    public sealed class CompanyPunctualityCheck : AdvisorCheck
    {
        /// <summary>Punctuality (the wait the timetable promises over the wait riders had), basis points, below which there is advice, and below which it is more pressing.</summary>
        public const int LowBp = 8_000, SevereBp = 6_000;

        public override string Id => "transport.company_punctuality";
        public override NotificationArea Area => NotificationArea.Transport;
        public override AdvisorCadence Cadence => AdvisorCadence.Monthly;
        public override long CooldownTicks => AdvisorBoard.Minutes(60);

        public override bool Evaluate(AdvisorReadings r, out Advice advice)
        {
            advice = default;
            if (r.CompanyName == null || r.CompanyPunctualityBp < 0 || r.CompanyPunctualityBp >= LowBp)
            {
                return false;
            }

            advice = new Advice(r.CompanyPunctualityBp < SevereBp ? 2 : 1, Importance.Notable,
                // TRANSLATORS: An advisor's title for a company's chief executive (issue #1411)
                Translations.T("Riders wait longer than the timetable says"),
                // TRANSLATORS: An advisor's text for a company's chief executive (issue #1411). {0} is the company's name (a proper name); {1} is a percentage
                Translations.T("Last month {0}'s vehicles kept {1} of the headways they promise.", r.CompanyName, DisplayUnits.Permille(r.CompanyPunctualityBp / 10)),
                // TRANSLATORS: An advisor's fix for a company's chief executive (issue #1411)
                Translations.T("Turn on headway holding, give the lines spare vehicles, or move stops off the jammed streets."));
            return true;
        }
    }

    /// <summary>The company's share of the town's riders fell.</summary>
    public sealed class CompanyShareCheck : AdvisorCheck
    {
        /// <summary>A fall of this many basis points of the town's riders in a month is worth telling.</summary>
        public const int FallBp = 500;

        public override string Id => "transport.company_share";
        public override NotificationArea Area => NotificationArea.Transport;
        public override AdvisorCadence Cadence => AdvisorCadence.Monthly;
        public override long CooldownTicks => AdvisorBoard.Minutes(60);

        public override bool Evaluate(AdvisorReadings r, out Advice advice)
        {
            advice = default;
            if (r.CompanyName == null || r.CompanyShareBp < 0 || r.CompanyShareBeforeBp < 0 || r.CompanyShareBeforeBp - r.CompanyShareBp < FallBp)
            {
                return false;
            }

            advice = new Advice(r.CompanyShareBp * 2 < r.CompanyShareBeforeBp ? 2 : 1, Importance.Notable,
                // TRANSLATORS: An advisor's title for a company's chief executive (issue #1411). {0} is the company's name (a proper name)
                Translations.T("{0} is losing riders", r.CompanyName),
                // TRANSLATORS: An advisor's text for a company's chief executive (issue #1411). {0} is a percentage; {1} is a percentage
                Translations.T("Its lines carried {0} of the town's riders last month, against {1} the month before.",
                    DisplayUnits.Permille(r.CompanyShareBp / 10), DisplayUnits.Permille(r.CompanyShareBeforeBp / 10)),
                // TRANSLATORS: An advisor's fix for a company's chief executive (issue #1411)
                Translations.T("Run its lines more often where people wait longest, and look at the lines panel for the ones left behind full."));
            return true;
        }
    }
}
