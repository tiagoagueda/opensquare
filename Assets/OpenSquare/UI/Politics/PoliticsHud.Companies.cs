using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    // The companies tab (issue #1411): each company's books, fleet and lines, the local player's own company first and
    // marked. Its chief executive's panels: the accounts (cash, where it stands, this month's money in and out by kind,
    // last month's and this year's result, punctuality and share), the fleet (vehicles by type, average age, in the
    // workshop) and the lines (each with yesterday's riders and how much of its cost fares covered). Pictures and figures;
    // what they are on mouse-over. Anyone may look; a company's decisions are taken with the lines and fleet tools,
    // and a utility company's in rows under its card (issue #1412, PoliticsHud.Utilities.cs).
    public sealed partial class PoliticsHud
    {
        static readonly (CompanyMoney money, IconKind icon, string tooltip)[] s_CompanyMoney =
        {
            (CompanyMoney.Fares, IconKind.Ticket, Translations.Mark("Fares the company keeps, this month")),
            (CompanyMoney.Contract, IconKind.Handshake, Translations.Mark("What the town pays it under contract, this month")),
            (CompanyMoney.Billing, IconKind.Income, Translations.Mark("Its customers' bills, this month")),
            // TRANSLATORS: a tooltip over an amount in a company's accounts: what other operators' trains paid to run through its own railway tunnel (issue #1414)
            (CompanyMoney.TunnelAccess, IconKind.RoadTunnel, Translations.Mark("Track access other trains paid in its tunnels, this month")),
            (CompanyMoney.Sales, IconKind.Shop, Translations.Mark("Vehicles sold, this month")),
            (CompanyMoney.Compensation, IconKind.Grant, Translations.Mark("What the town paid to cover its loss")),
            (CompanyMoney.Capital, IconKind.Savings, Translations.Mark("Capital its owners put in")),
            (CompanyMoney.Staff, IconKind.Person, Translations.Mark("Crews and their overheads, this month")),
            (CompanyMoney.Energy, IconKind.PowerLine, Translations.Mark("Energy and wear on the way, this month")),
            (CompanyMoney.Fleet, IconKind.BusDepot, Translations.Mark("The fleet's maintenance and insurance")),
            (CompanyMoney.Vehicles, IconKind.Transport, Translations.Mark("Vehicles bought, this month")),
            (CompanyMoney.Repairs, IconKind.Construction, Translations.Mark("Repairs after breakdowns, this month")),
            (CompanyMoney.TrackAccess, IconKind.Train, Translations.Mark("Track access on the main lines, this month")),
            (CompanyMoney.Rent, IconKind.Tax, Translations.Mark("Concession rent and penalties to the town, this month")),
            (CompanyMoney.Works, IconKind.Construction, Translations.Mark("Networks it built, this month")),
            (CompanyMoney.Upkeep, IconKind.Utilities, Translations.Mark("Running and keeping up its networks, terminals and tunnels")),
            (CompanyMoney.TownShare, IconKind.Export, Translations.Mark("Its surplus, handed to the town")),
        };

        void CompaniesTab(VisualElement into, PoliticsWorld w)
        {
            GovernanceState state = GovernanceSession.Current;
            if (state == null || state.Definition.Organisations.Count == 0)
            {
                into.Add(Ui.Text("This town's rules have no companies.", "os-dim"));
                return;
            }

            int local = GovernanceSession.LocalPlayer;
            var mine = new HashSet<string>(state.OrganisationsOf(local).Select(o => o.Id));
            int month = (int)GameCalendar.MonthNumber(w.Day * GameCalendar.MsPerDay);
            TransportSystem transport = TransportSystem.Of(Unity.Entities.World.DefaultGameObjectInjectionWorld);
            foreach (OrganisationDefinition org in state.Definition.Organisations.OrderBy(o => mine.Contains(o.Id) ? 0 : 1))
            {
                CompanyCard(into, org, CompanyAccounts.Current.Of(org.Id), month, mine.Contains(org.Id), state.IsPlayed(org.Id), transport, w.Day);
                if (mine.Contains(org.Id)) UtilityCompanyPanels(into, org); // issue #1412: PoliticsHud.Utilities.cs
            }

            // TRANSLATORS: A note under the companies tab (issue #1411)
            into.Add(Ui.Text("The town covers its own company's losses. Any other company that ends four months in a row overdrawn, or owes more than its debt limit at a month's end, is insolvent, and the town takes over what it ran.",
                "os-small", "os-dim"));
        }

        void CompanyCard(VisualElement into, OrganisationDefinition org, CompanyBook book, int month, bool mine, bool played, TransportSystem transport, long day)
        {
            var head = Ui.Box("os-row");
            var icon = new Icon(mine ? IconKind.Briefcase : IconKind.Building);
            head.Add(icon);
            head.Add(Ui.Raw(org.Name, "os-politics-name", "os-grow")); // a proper name
            if (mine)
            {
                // TRANSLATORS: A tooltip on the card of the company the player runs, in the companies tab (issue #1411)
                head.tooltip = Translations.T("Your company");
            }
            else
            {
                head.tooltip = played
                    ? Translations.T("Another player runs it")
                    : org.Kind == OrganisationKind.PublicCompany
                        // TRANSLATORS: A tooltip in the companies tab (issue #1411), on the town's own company when nobody plays it
                        ? Translations.T("Nobody plays it: it runs on its own, and the town covers its losses")
                        // TRANSLATORS: A tooltip in the companies tab (issue #1411), on a private company nobody plays
                        : Translations.T("Nobody plays it: it runs on its own, and it can go insolvent like any company");
            }

            if (book != null)
            {
                head.Add(CompanyStat(IconKind.Savings, Euros(book.CashCents), Translations.T("Cash in hand")));
                if (book.Standing == CompanyStanding.Overdrawn)
                {
                    long limit = org.DebtLimitCents;
                    bool near = -book.CashCents >= limit - limit / 4;
                    var warn = new Icon(book.MonthsToInsolvency == 0 || near ? IconKind.Critical : IconKind.Warning);
                    warn.tooltip = book.MonthsToInsolvency == 0
                        // TRANSLATORS: A tooltip in the companies tab (issue #1411). {0} is an amount of money
                        ? Translations.T("Overdrawn: if it still is at the end of this month, or owes more than {0}, it is insolvent", Euros(limit))
                        // TRANSLATORS: A tooltip in the companies tab (issue #1411). {0} is a count of months, 2 or more; {1} is an amount of money
                        : Translations.T("Overdrawn: {0} months to get back in credit, and owing more than {1} at a month's end, it is insolvent at once",
                            DisplayUnits.Count(book.MonthsToInsolvency + 1), Euros(limit));
                    head.Add(warn);
                }

                if (book.IsOut)
                {
                    long back = GameCalendar.ToMilliseconds(1970 + book.OutUntilMonth / 12, book.OutUntilMonth % 12 + 1, 1);
                    // TRANSLATORS: A tooltip in the companies tab (issue #1786), on a company that went insolvent. {0} is a date
                    head.Add(CompanyStat(IconKind.Clock, GameDates.Day(back), Translations.T("Out of business until {0}: it takes no lines and no concessions", GameDates.Day(back))));
                }

                if (book.Insolvencies > 0)
                {
                    // TRANSLATORS: A tooltip in the companies tab (issue #1411). {0} is a count
                    head.Add(CompanyStat(IconKind.Ban, DisplayUnits.Count(book.Insolvencies), Translations.T("Times it went insolvent: {0}", DisplayUnits.Count(book.Insolvencies))));
                }
            }

            into.Add(head);
            if (Simulation.Utilities.TelecomCompanies.OperatorOf(org) is string telecom) TelecomRow(into, telecom);
            if (Simulation.Utilities.PowerLinkCompanies.OperatorOf(org) is string link) PowerLinkRow(into, link);
            if (book == null)
            {
                into.Add(Ui.Text("No books yet: they open with its first money.", "os-small", "os-dim"));
                return;
            }

            // The accounts: this month's money by kind.
            CompanyMonth now = book.Of(month);
            if (now != null)
            {
                var money = Ui.Box("os-row", "os-politics-stats");
                foreach ((CompanyMoney m, IconKind i, string tip) in s_CompanyMoney)
                {
                    if (now[m] > 0) money.Add(CompanyStat(i, Euros(now[m]), Translations.T(tip)));
                }

                into.Add(money);
            }

            var result = Ui.Box("os-row", "os-politics-stats");
            CompanyMonth last = book.Of(book.SettledMonth);
            if (last != null)
            {
                result.Add(CompanyStat(last.OperatingCents >= 0 ? IconKind.Income : IconKind.Expense, Euros(last.OperatingCents),
                    Translations.T("Last month: what it earned less what it spent")));
                if (last.PunctualityBp >= 0) result.Add(CompanyStat(IconKind.Clock, Percent(last.PunctualityBp), Translations.T("Last month: the headways its vehicles kept")));
                if (last.ShareBp >= 0) result.Add(CompanyStat(IconKind.Residents, Percent(last.ShareBp), Translations.T("Last month: its share of the riders on the town's lines")));
            }

            CompanyMonth year = book.Year(GameCalendar.YearOf(day * GameCalendar.MsPerDay));
            result.Add(CompanyStat(year.OperatingCents >= 0 ? IconKind.Income : IconKind.Expense, Euros(year.OperatingCents),
                Translations.T("This year: what it earned less what it spent")));
            into.Add(result);

            if (transport == null) return;

            // The fleet: its vehicles by type, their average age, those in the workshop.
            var byType = new SortedDictionary<string, (int count, long ageDays, int workshop)>(System.StringComparer.Ordinal);
            foreach (FleetVehicle v in transport.Fleet.Vehicles)
            {
                if (v.OperatorId == null || !org.OwnsKey(Owners.TransitOperator(v.OperatorId))) continue;
                byType.TryGetValue(v.TypeId, out (int count, long ageDays, int workshop) t);
                byType[v.TypeId] = (t.count + 1, t.ageDays + v.AgeDays(day), t.workshop + (v.State == FleetVehicleState.Workshop ? 1 : 0));
            }

            if (byType.Count > 0)
            {
                var fleet = Ui.Box("os-row", "os-politics-stats");
                foreach (KeyValuePair<string, (int count, long ageDays, int workshop)> t in byType)
                {
                    TransitVehicleType type = TransitVehicleCatalog.Type(t.Key);
                    string name = type != null ? Translations.T(type.Name) : t.Key;
                    // TRANSLATORS: A tooltip in the companies tab (issue #1411). {0} is a vehicle's name; {1} is a count; {2} is a number of years; {3} is a count
                    string tip = Translations.T("{0}: {1} vehicles, {2} years old on average, {3} in the workshop", name, DisplayUnits.Count(t.Value.count),
                        DisplayUnits.Number(t.Value.ageDays / 365.0 / t.Value.count, "0.0"), DisplayUnits.Count(t.Value.workshop));
                    fleet.Add(CompanyStat(IconKind.Transport, DisplayUnits.Count(t.Value.count), tip));
                }

                into.Add(fleet);
            }

            // The lines: yesterday's riders and cost recovery.
            BusService buses = transport.Buses;
            var lines = Ui.Box("os-row", "os-politics-stats");
            foreach (BusService.Line line in buses.Lines.OrderBy(l => l.Number))
            {
                if (line.Operator == null || !org.OwnsKey(Owners.TransitOperator(line.Operator.Id))) continue;
                buses.Book.Yesterday.TryGetValue(line.Number, out LineDayStats stats);
                LineDayReport report = LineDayReport.Of(stats, line.Type, line.Runs.Count, buses.Book.TripsPerRider);
                var badge = Ui.Raw(line.Number.ToString(Translations.Culture), "os-stat-value", "os-lead");
                // TRANSLATORS: A tooltip in the companies tab (issue #1411). {0} is the line; {1} is a count of riders; {2} is a percentage
                badge.tooltip = Translations.T("Line {0} yesterday: {1} riders, fares covered {2} of its cost", line.Number,
                    DisplayUnits.Count(report.Riders), Percent(report.CostRecoveryBp));
                lines.Add(badge);
            }

            if (lines.childCount > 0) into.Add(lines);
        }

        static VisualElement CompanyStat(IconKind icon, string value, string tooltip)
        {
            var box = Ui.Box("os-stat");
            box.Add(new Icon(icon));
            box.Add(Ui.Raw(value, "os-stat-value"));
            box.tooltip = tooltip;
            return box;
        }
    }
}
