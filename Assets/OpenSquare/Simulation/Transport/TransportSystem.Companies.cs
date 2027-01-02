using System.Collections.Generic;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    // Companies' own books (issue #1411, CompanyAccounts): what each transit operator's company earns and spends, booked
    // as it happens — legs (crews, energy, the town's price per km, track access), fares it keeps, vehicles bought, sold
    // and repaired, and each month its fleet's maintenance and insurance — then each month settled, and a private company
    // that stays overdrawn, or goes past its debt limit, wound up: its lines and vehicles go to the town's own company, its conceded utility layers
    // back to the town. The town's budget is paid as before, but for its own company's track access (BusService); the
    // town's own company's books mirror it.
    public sealed partial class TransportSystem
    {
        readonly List<BusService.CompanyMoneyNote> m_CompanyMoney = new List<BusService.CompanyMoneyNote>();
        readonly List<(string op, long riders, long waited, long scheduled)> m_CompanyRiders = new List<(string, long, long, long)>();

        /// <summary>Each tick, with the town's money: the legs, fares and riders of the companies' lines.</summary>
        internal void BookCompanyMoney()
        {
            m_CompanyMoney.Clear();
            m_CompanyRiders.Clear();
            Buses.TakeCompanyMoney(m_CompanyMoney);
            long town = Buses.TakeRiders(m_CompanyRiders);
            GovernanceDefinition d = CompanyBooks.Definition;
            if (d == null || (m_CompanyMoney.Count == 0 && m_CompanyRiders.Count == 0 && town == 0)) return;
            CompanyAccounts accounts = CompanyAccounts.Current;
            int month = CompanyBooks.MonthOf(TodayMs());
            long trackAccess = TransitRules.Current.TrackAccessPerKmCents;
            foreach (BusService.CompanyMoneyNote n in m_CompanyMoney)
            {
                if (n.TunnelOwner != null)
                {
                    CompanyBooks.Book(CompanyRoutes.OfOperator(d, n.TunnelOwner), month, CompanyMoney.TunnelAccess, n.AccessCents); // #1414
                    continue;
                }

                OrganisationDefinition org = CompanyRoutes.OfOperator(d, n.Operator.Id);
                if (org == null) continue;
                if (n.Type != null) CompanyRoutes.BookLeg(accounts, org, month, n.Operator, n.Type, n.Km, n.Hours, trackAccess, n.Access);
                else CompanyRoutes.BookFare(accounts, org, month, n.Operator, n.FareCents);
            }

            foreach ((string op, long riders, long waited, long scheduled) in m_CompanyRiders)
            {
                OrganisationDefinition org = CompanyRoutes.OfOperator(d, op);
                if (org != null) accounts.Ridership(org.Id, org.CapitalCents, month, riders, waited, scheduled, 0);
            }

            if (town <= 0) return;
            foreach (OrganisationDefinition org in CompanyBooks.TransitCompanies(d))
            {
                accounts.Ridership(org.Id, org.CapitalCents, month, 0, 0, 0, town);
            }
        }

        /// <summary>
        /// Whether the company of operator <paramref name="operatorId"/> buys a vehicle at <paramref name="cents"/>, and books
        /// it: a company the town does not pay for buys out of its own cash, played or not; the town's own
        /// company's purchase (<paramref name="townPaid"/>, already paid on the budget) is only mirrored.
        /// </summary>
        bool CompanyBuys(string operatorId, long cents, bool townPaid)
        {
            OrganisationDefinition org = CompanyBooks.OfOperator(operatorId);
            if (org == null) return true;
            if (!townPaid && !CompanyBooks.CanAfford(org, cents)) return false;
            CompanyBooks.Book(org, CompanyBooks.MonthOf(TodayMs()), CompanyMoney.Vehicles, cents);
            return true;
        }

        /// <summary>
        /// Auto-replace for concessionaires (issue #1412), by each one's own rules (<see cref="CompanyTerms.RenewalsOf"/>):
        /// as the city's (RenewWornVehicles), but the company pays out of its cash and keeps what the old ones fetch.
        /// An operator without rules keeps its worn vehicles, as while nobody ever played it.
        /// </summary>
        internal bool RenewCompanies(long day, long calendarMs)
        {
            bool free = Core.GameSession.IsScenarioEditor;
            int sold = 0;
            foreach (string op in CompanyTerms.Current.RenewingOperators)
            {
                if (PaidByCity(op)) continue;
                var moved = new List<int>();
                sold += Fleet.Renew(day, m_Demands, o => o == op,
                    (line, model) => TransportEditor.RenewalFits(EntityManager, line.Line, line.TypeId, model),
                    model => free || (TransitVehicleCatalog.Offered(model, calendarMs) && CompanyBuys(op, model.PurchaseCents, townPaid: false)),
                    (vehicle, cents) =>
                    {
                        if (!free) CompanySells(op, cents);
                    },
                    moved, CompanyTerms.Current.RenewalsOf(op));
                foreach (FleetDemand d in m_Demands)
                {
                    if (moved.Contains(d.Line)) TransportEditor.SetLineTypes(EntityManager, d.Line, d.TypeId, d.Mix);
                }
            }

            return sold > 0;
        }

        /// <summary>A vehicle of operator <paramref name="operatorId"/> sold for <paramref name="cents"/>: to its company.</summary>
        void CompanySells(string operatorId, long cents) =>
            CompanyBooks.Book(CompanyBooks.OfOperator(operatorId), CompanyBooks.MonthOf(TodayMs()), CompanyMoney.Sales, cents);

        /// <summary>
        /// Once a calendar day, after the fleet's step: each company's repairs, yesterday's riders are already booked as
        /// they boarded; then, once a month is over, each company's fleet's maintenance and insurance for it, its
        /// conceded networks' running and upkeep, and the month settled.
        /// </summary>
        internal void KeepCompanies(long day, long calendarMs, List<FleetEvent> events)
        {
            GovernanceDefinition d = CompanyBooks.Definition;
            if (d == null) return;
            int month = CompanyBooks.MonthOf(calendarMs);
            foreach (FleetEvent e in events)
            {
                if (e.Kind == FleetEventKind.BrokeDown && e.Cents > 0)
                {
                    CompanyBooks.Book(CompanyRoutes.OfOperator(d, e.OperatorId), month, CompanyMoney.Repairs, e.Cents);
                }
            }

            SettleCompanies(d, day, month - 1, calendarMs);
        }

        void SettleCompanies(GovernanceDefinition d, long day, int ended, long calendarMs)
        {
            CompanyAccounts accounts = CompanyAccounts.Current;
            bool due = false;
            foreach (CompanyBook b in accounts.Books)
            {
                if (b.SettledMonth < ended) due = true;
            }

            if (!due) return;

            // The fleet's fixed costs of the month that ended, for each company already keeping books then.
            var fleet = new SortedDictionary<string, long>(System.StringComparer.Ordinal);
            foreach (FleetVehicle v in Fleet.Vehicles)
            {
                OrganisationDefinition org = CompanyRoutes.OfOperator(d, v.OperatorId);
                CompanyBook b = org == null ? null : accounts.Of(org.Id);
                if (b == null || b.SettledMonth >= ended) continue;
                fleet.TryGetValue(org.Id, out long cents);
                fleet[org.Id] = cents + FleetEconomics.YearlyFixedCents(v, day) / 12;
            }

            foreach (KeyValuePair<string, long> f in fleet)
            {
                CompanyBooks.Book(d.Organisation(f.Key), ended, CompanyMoney.Fleet, f.Value);
            }

            // Running and keeping up the networks each company holds in concession.
            foreach (KeyValuePair<UtilityLayer, long> layer in UtilityCostSystem.LastConceded)
            {
                OrganisationDefinition org = CompanyBooks.OfLayer(layer.Key);
                CompanyBook b = org == null ? null : accounts.Of(org.Id);
                if (b == null || b.SettledMonth >= ended) continue;
                long cents = layer.Value;
                // Its player keeps the network up better or worse than it needs (issue #1412).
                if (ConcessionContracts.TryGet(EntityManager, layer.Key, out Core.Utilities.ConcessionContract contract) &&
                    UtilityCostSystem.LastConcededUpkeep.TryGetValue(layer.Key, out long upkeep))
                {
                    cents += upkeep * (UtilityConcessions.UpkeepCostBp(contract.Upkeep) - 10_000) / 10_000;
                }

                CompanyBooks.Book(org, ended, CompanyMoney.Upkeep, cents);
            }

            TelecomCompanies.BookMonth(EntityManager, d, ended); // subscribers, and what the masts and cables cost to run (#1412)
            PowerLinkCompanies.BookMonth(EntityManager, d, ended); // what direct-current links earn and cost to keep up (#1756)

            InfrastructureOwners.BookMonth(EntityManager, d, ended); // the upkeep of its own terminals and tunnels (#1414)

            GovernanceState state = GovernanceSession.Current;
            foreach (CompanySettlement s in accounts.Settle(ended, id => CompanyRoutes.CoverOf(state, d.Organisation(id)),
                         id => d.Organisation(id)?.DebtLimitCents ?? long.MaxValue))
            {
                OrganisationDefinition org = d.Organisation(s.Organisation);
                if (org == null) continue;
                if (s.Event == CompanyEvent.Insolvent) WindUp(org);
                TellCompany(org, s, calendarMs);
            }
        }

        /// <summary>
        /// A private company gone insolvent, played or not: the town takes over what it ran. Its lines and vehicles go to the town's own
        /// company, the layers and projects it held in concession back to the town. It is out of business for
        /// <see cref="CompanyAccounts.YearsOut"/> years (issue #1786); then its owners start it again with its capital, and the town may hand it lines again, dearer.
        /// </summary>
        internal void WindUp(OrganisationDefinition org)
        {
            EntityManager em = EntityManager;
            var numbers = new List<int>();
            foreach ((Entity _, BusLine line) in TransportEditor.Lines(em))
            {
                if (org.OwnsKey(Owners.TransitOperator(line.OperatorId))) numbers.Add(line.Number);
            }

            numbers.Sort();
            foreach (int number in numbers)
            {
                TransportEditor.SetLineService(em, number, null, null, TransitOperator.MunicipalId, null, null);
            }

            foreach (FleetVehicle v in Fleet.Vehicles)
            {
                if (v.OperatorId != null && org.OwnsKey(Owners.TransitOperator(v.OperatorId))) v.OperatorId = TransitOperator.MunicipalId;
            }

            foreach (Core.Utilities.ConcessionContract c in ConcessionContracts.All(em))
            {
                if (c.Outside || !org.OwnsKey(Owners.UtilityConcession(DataTable.SnakeCase(c.Layer.ToString())))) continue; // another firm's project goes on (#1412)
                ConcessionContracts.End(em, c.Layer, c.Facility);
                if (!c.IsProject) UtilityEditor.SetOperator(em, c.Layer, UtilityOperator.Direct);
            }

            TelecomCompanies.WindUp(em, org); // its masts and cables to whoever the rules give their layer (#1412)
            PowerLinkCompanies.WindUp(em, org); // its power links likewise (#1756)

            InfrastructureOwners.WindUp(em, org); // its terminals and tunnels to whoever the rules say (#1414)

            m_FleetDirty = true;
            m_Upkeep = -1;
        }

        /// <summary>The notices of a company's month: overdrawn, recovered, insolvent.</summary>
        static void TellCompany(OrganisationDefinition org, in CompanySettlement s, long calendarMs)
        {
            LocalText title;
            Importance importance;
            switch (s.Event)
            {
                case CompanyEvent.Overdrawn:
                case CompanyEvent.StillOverdrawn:
                    int left = System.Math.Max(0, CompanyAccounts.GraceMonths - s.OverdrawnMonths);
                    importance = left == 0 || NearDebtLimit(-s.CashCents, s.DebtLimitCents) ? Importance.Critical : Importance.Warning;
                    title = left == 0
                        // TRANSLATORS: A notice about a company's accounts (issue #1411). {0} is the company's name (a proper name); {1} and {2} are amounts of money
                        ? new LocalText("{0} is still overdrawn by {1}: if it is at the end of this month, or owes more than {2}, it is insolvent.",
                            org.Name, LocalText.Money(-s.CashCents), LocalText.Money(s.DebtLimitCents))
                        // TRANSLATORS: A notice about a company's accounts (issue #1411). {0} is the company's name (a proper name); {1} and {3} are amounts of money; {2} is a count of months, 2 or more
                        : new LocalText("{0} is overdrawn by {1}: {2} months to get back in credit, and owing more than {3} at a month's end, it is insolvent at once.",
                            org.Name, LocalText.Money(-s.CashCents), left + 1, LocalText.Money(s.DebtLimitCents));
                    break;
                case CompanyEvent.Recovered:
                    importance = Importance.Info;
                    // TRANSLATORS: A notice about a company's accounts (issue #1411). {0} is the company's name (a proper name)
                    title = new LocalText("{0} is back in credit.", org.Name);
                    break;
                case CompanyEvent.Insolvent:
                    importance = Importance.Critical;
                    title = s.PastDebtLimit
                        // TRANSLATORS: A notice about a company's accounts (issue #1411). {0} is the company's name (a proper name); {1} is an amount of money; {2} is a count of years
                        ? new LocalText("{0} owes more than its limit of {1} and is insolvent: the town takes over its lines and networks, and it is out of business for {2} years.",
                            org.Name, LocalText.Money(s.DebtLimitCents), CompanyAccounts.YearsOut)
                        // TRANSLATORS: A notice about a company's accounts (issue #1411). {0} is the company's name (a proper name); {1} is a count of years
                        : new LocalText("{0} is insolvent: the town takes over its lines and networks, and it is out of business for {1} years.", org.Name, CompanyAccounts.YearsOut);
                    break;
                case CompanyEvent.Returned:
                    importance = Importance.Info;
                    // TRANSLATORS: A notice about a company's accounts (issue #1786). {0} is the company's name (a proper name)
                    title = new LocalText("{0} is back in business after its insolvency, and asks more for its contracts than before.", org.Name);
                    break;
                default:
                    return;
            }

            NotificationFeed.Post(calendarMs, NotificationArea.Finance, importance, title, source: "companies");
        }

        /// <summary>Whether an overdraft of <paramref name="owedCents"/> is three quarters or more of the debt limit.</summary>
        static bool NearDebtLimit(long owedCents, long limitCents) => owedCents > 0 && owedCents >= limitCents - limitCents / 4;
    }
}
