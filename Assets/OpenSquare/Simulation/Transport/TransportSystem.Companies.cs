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
    // and repaired, and each month its fleet's maintenance and insurance — then each month settled, and a played company
    // that stays overdrawn wound up: its lines and vehicles go to the town's own company, its conceded utility layers
    // back to the town. The town's budget is paid exactly as before; the town's own company's books mirror it.
    public sealed partial class TransportSystem
    {
        readonly List<BusService.CompanyMoneyNote> m_CompanyMoney = new List<BusService.CompanyMoneyNote>();
        readonly List<(string op, long riders, long waited, long scheduled)> m_CompanyRiders = new List<(string, long, long, long)>();

        /// <summary>Each tick, with the town's money: the legs, fares and riders of the companies' lines.</summary>
        void BookCompanyMoney()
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
                OrganisationDefinition org = CompanyRoutes.OfOperator(d, n.Operator.Id);
                if (org == null) continue;
                if (n.Type != null) CompanyRoutes.BookLeg(accounts, org, month, n.Operator, n.Type, n.Km, n.Hours, trackAccess);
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
        /// it: a company the town does not pay for buys out of its own cash while a person plays it; the town's own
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
                if (b != null && b.SettledMonth < ended) CompanyBooks.Book(org, ended, CompanyMoney.Upkeep, layer.Value);
            }

            GovernanceState state = GovernanceSession.Current;
            foreach (CompanySettlement s in accounts.Settle(ended, id => CompanyRoutes.CoverOf(state, d.Organisation(id))))
            {
                OrganisationDefinition org = d.Organisation(s.Organisation);
                if (org == null) continue;
                if (s.Event == CompanyEvent.Insolvent) WindUp(org);
                TellCompany(org, s, calendarMs);
            }
        }

        /// <summary>
        /// A played company gone insolvent: the town takes over what it ran. Its lines and vehicles go to the town's own
        /// company, the layers and projects it held in concession back to the town. Its books start again from its capital,
        /// and the town may hand it lines again.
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
                if (!org.OwnsKey(Owners.UtilityConcession(DataTable.SnakeCase(c.Layer.ToString())))) continue;
                ConcessionContracts.End(em, c.Layer, c.Facility);
                if (!c.IsProject) UtilityEditor.SetOperator(em, c.Layer, UtilityOperator.Direct);
            }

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
                    importance = left <= 1 ? Importance.Critical : Importance.Warning;
                    title = left == 0
                        // TRANSLATORS: A notice about a company's accounts (issue #1411). {0} is the company's name (a proper name)
                        ? new LocalText("{0} is still overdrawn: if it is at the end of this month, it is insolvent.", org.Name)
                        : left == 1
                            // TRANSLATORS: A notice about a company's accounts (issue #1411). {0} is the company's name (a proper name)
                            ? new LocalText("{0} is still overdrawn: one more month and it is insolvent.", org.Name)
                            // TRANSLATORS: A notice about a company's accounts (issue #1411). {0} is the company's name (a proper name); {1} is a count of months, 2 or more
                            : new LocalText("{0} is overdrawn: {1} months to get back in credit, or it is insolvent.", org.Name, left);
                    break;
                case CompanyEvent.Recovered:
                    importance = Importance.Info;
                    // TRANSLATORS: A notice about a company's accounts (issue #1411). {0} is the company's name (a proper name)
                    title = new LocalText("{0} is back in credit.", org.Name);
                    break;
                case CompanyEvent.Insolvent:
                    importance = Importance.Critical;
                    // TRANSLATORS: A notice about a company's accounts (issue #1411). {0} is the company's name (a proper name)
                    title = new LocalText("{0} is insolvent: the town takes over its lines and networks, and its owners start it again.", org.Name);
                    break;
                default:
                    return;
            }

            NotificationFeed.Post(calendarMs, NotificationArea.Finance, importance, title, source: "companies");
        }
    }
}
