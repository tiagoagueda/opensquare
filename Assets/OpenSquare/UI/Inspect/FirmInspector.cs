using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Zoning;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Inspects a firm (issue #91): its industry and what it does, whether it
    /// is open now and its hours, what holds it back today (each outage at its
    /// premises and what it costs, inputs running short), its workers and
    /// wages by skill, last month's and this month's accounts, its cash and
    /// how it is doing, its premises and rent, its stock of each good it
    /// makes, uses or sells, and the deliveries on their way from its
    /// suppliers and to its customers.
    /// <para>
    /// The target's <see cref="InspectTarget.Id"/> is the firm's id and its
    /// entity the building it works in (or <see cref="Entity.Null"/>). Opened
    /// from the firm row of the building panel; a click on the city picks
    /// the building, so <see cref="TryPick"/> finds nothing and this
    /// inspector is not registered for clicks. Read only: the economy keeps
    /// two months of accounts per firm, so that is the history shown.
    /// </para>
    /// </summary>
    public sealed class FirmInspector : IInspector
    {
        public static readonly FirmInspector Instance = new FirmInspector();

        /// <summary>Deliveries listed each way before the rest are summed up.</summary>
        const int MaxShipmentRows = 5;

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            return false;
        }

        public bool Exists(EntityManager em, in InspectTarget target) =>
            EconomySession.Current?.FirmById((int)target.Id) != null;

        /// <summary>Opens the inspect panel on a firm, working in <paramref name="building"/> (or Entity.Null).</summary>
        public static void Open(Entity building, int firmId)
        {
            InspectPanel panel = Object.FindAnyObjectByType<InspectPanel>();
            if (panel != null) panel.Show(Instance, new InspectTarget(building, firmId));
        }

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            EconomyWorld economy = EconomySession.Current;
            Firm f = economy?.FirmById((int)target.Id);
            if (f == null || f.Industry == null)
            {
                return;
            }

            long now = CalendarNow(em);
            IndustryDef industry = f.Industry;
            view.Title(KindIcon(industry.Kind), Translations.T(industry.Name),
                // TRANSLATORS: A heading in the firm inspector. {0} is the t; {1} is the day
                Translations.T("{0} · founded on {1}", Translations.T(FirmFacts.Kind(industry.Kind)), GameDates.Day(f.FoundedMs)));

            Entity building = target.Entity;
            if (building != Entity.Null && em.Exists(building) && em.HasComponent<Building>(building))
            {
                // TRANSLATORS: A row in a panel in the firm inspector, beside the building icon. {0} is the building name
                Link(view.Row(IconKind.Building, Translations.T("Premises: {0}", BuildingName(em, building)), Translations.T("Click to look at the building")),
                    () => OpenBuilding(building));
                FirmSidingCard.Link(em, building, view); // its own railway siding (#1363)
            }

            Status(economy, f, now, view);
            HeldBack(economy, f, view);
            Workers(f, view);
            Money(economy, f, view);
            Goods(economy, f, view);
            Trade(economy, f, view);
        }

        // ---- Open, outlook ----

        static void Status(EconomyWorld economy, Firm f, long now, InspectView view)
        {
            OpeningHours hours = f.Hours;
            view.Row(IconKind.Clock, FirmFacts.OpenNow(f.State, f.WorkPermille, hours, now), FirmFacts.HoursText(hours));
            view.Row(IconKind.Calendar, FirmFacts.HoursText(hours),
                f.Industry.CustomerFacing ? Translations.T("Its staff come half an hour before it opens") : Translations.T("Its staff start within an hour and a half of opening"));

            int idle = f.HasPremises ? f.IdleMonths : 0; // without premises they count something else, said below
            Fact outlook = FirmFacts.Outlook(f.State, f.LossMonths, idle, f.Cash, f.LastMonth.Wages);
            string why = idle > 0
                // TRANSLATORS: A text in the firm inspector. {0} is the count
                ? Translations.N(idle, "Idle {0} month in a row; a firm closes after four", "Idle {0} months in a row; a firm closes after four")
                : f.LossMonths > 0
                    // TRANSLATORS: A text in the firm inspector. {0} is the count
                    ? Translations.N(f.LossMonths, "Lost money {0} month in a row; three months of losses with no cash close it", "Lost money {0} months in a row; three months of losses with no cash close it")
                    : Translations.T("It grows when it sells well and is fully staffed, and shrinks when it loses money");
            view.Row(IconKind.Statistics, outlook, why);
        }

        // ---- What holds it back ----

        static void HeldBack(EconomyWorld economy, Firm f, InspectView view)
        {
            if (f.State != FirmState.Active)
            {
                return;
            }

            SiteServices services = economy.Services.Utilities.TryGetServices(f.SiteId, out SiteServices found) ? found : SiteServices.All;
            List<FirmHoldback> holdbacks = FirmFacts.Holdbacks(f.Industry, services);
            var shortInputs = new List<GoodDef>();
            if (f.Workers > 0 && f.Industry.Kind != IndustryKind.Retail)
            {
                foreach (GoodRate r in f.Industry.Inputs)
                {
                    GoodDef g = economy.Catalog.Goods[r.Good];
                    if (!g.IsService && f.Stock[r.Good] < r.MuKept(f.Workers)) shortInputs.Add(g);
                }
            }

            if (!f.HasPremises)
            {
                view.Section(IconKind.Warning, Translations.T("Held back today"));
                // TRANSLATORS: A row in the firm inspector: the firm's building was pulled down, burnt or abandoned
                view.Row(IconKind.Building, Translations.T("Its building has gone"),
                    Translations.T("It looks for other premises every morning, and closes after a month without any"), FactTone.Bad);
                return;
            }

            if (holdbacks.Count == 0 && shortInputs.Count == 0 && f.WorkPermille >= FirmOutages.Full)
            {
                return;
            }

            view.Section(IconKind.Warning, Translations.T("Held back today"));
            if (f.WorkPermille < FirmOutages.Full)
            {
                // TRANSLATORS: A row in a panel in the firm inspector, beside the warning icon. {0} is a percentage
                view.Row(IconKind.Warning, f.WorkPermille == 0 ? Translations.T("Shut today: it cannot work at all") : Translations.T("Doing {0} of its usual work", DisplayUnits.Permille(f.WorkPermille)),
                    Translations.T("Checked each morning from the utilities at its premises"), f.WorkPermille == 0 ? FactTone.Bad : FactTone.Warning);
            }

            foreach (FirmHoldback h in holdbacks)
            {
                view.Row(HoldbackIcon(h.English), Translations.T(h.English),
                    // TRANSLATORS: A row in a panel in the firm inspector. {0} is a percentage
                    h.WorkPermille == 0 ? Translations.T("On its own this shuts it") : Translations.T("On its own this leaves {0} of its usual work", DisplayUnits.Permille(h.WorkPermille)),
                    h.WorkPermille == 0 ? FactTone.Bad : FactTone.Warning);
            }

            foreach (GoodDef g in shortInputs)
            {
                view.Row(IconKind.Freight, Translations.T("Short of {0}", Translations.T(g.Name)),
                    Translations.T("Less than a day's worth in stock: it makes only what its inputs allow until deliveries arrive"), FactTone.Warning);
            }
        }

        // ---- Workers and wages ----

        static void Workers(Firm f, InspectView view)
        {
            int residents = 0, commuters = 0;
            long wages = 0;
            foreach (Employee e in f.Employees)
            {
                if (e.HouseholdId >= 0) residents++;
                else commuters++;
                wages += e.MonthlyWageCents;
            }

            // TRANSLATORS: A text in the firm inspector, beside the jobs icon. {0} is the count
            view.Section(IconKind.Jobs, Translations.N(f.TargetWorkers, "{0} job", "{0} jobs"));
            Fact staffing = FirmFacts.Staffing(f.Workers, f.TargetWorkers);
            view.Row(IconKind.Work, Translations.T(staffing.English, f.Workers, f.TargetWorkers),
                // TRANSLATORS: A row in a panel in the firm inspector, beside the work icon. {0} is the residents; {1} is the commuters; {2} is the capacity
                Translations.T("{0} living in the city, {1} commuting in from outside. Its premises hold up to {2}.", residents, commuters, f.Capacity), staffing.Tone);
            if (f.Workers > 0)
            {
                // TRANSLATORS: A row in a panel in the firm inspector, beside the money icon. {0} is an amount of money
                view.Row(IconKind.Money, Translations.T("Wages: {0} a month", DisplayUnits.Money(wages / 100.0)),
                    // TRANSLATORS: A row in a panel in the firm inspector, beside the money icon. {0} is an amount of money
                    Translations.T("{0} a month per worker on average", DisplayUnits.Money(wages / 100.0 / f.Workers)));
            }

            for (int s = 0; s < GoodDef.SkillCount; s++)
            {
                int want = f.TargetAt((SkillLevel)s);
                int have = 0;
                long pay = 0;
                foreach (Employee e in f.Employees)
                {
                    if ((int)e.Skill != s) continue;
                    have++;
                    pay += e.MonthlyWageCents;
                }

                if (want == 0 && have == 0) continue;
                string skill = Translations.TC("skill", HouseholdFacts.Skill(s));
                view.Row(IconKind.Briefcase,
                    // TRANSLATORS: "{0}: {1} of {2}, {3} a month e": A row in a panel in the firm inspector, beside the briefcase icon. {0} is the skill; {1} is the have; {2} is the want; {3} is an amount of money | "{0}: {1} of {2}": A row in a panel in the firm inspector, beside the briefcase icon. {0} is the skill; {1} is the have; {2} is the want
                    have > 0 ? Translations.T("{0}: {1} of {2}, {3} a month each", skill, have, want, DisplayUnits.Money(pay / 100.0 / have)) : Translations.T("{0}: {1} of {2}", skill, have, want),
                    // TRANSLATORS: A row in a panel in the firm inspector, beside the briefcase icon. {0} is the count
                    want > have ? Translations.N(want - have, "{0} job open", "{0} jobs open") : null,
                    want > have ? FactTone.Warning : FactTone.Normal);
            }
        }

        // ---- Money ----

        static void Money(EconomyWorld economy, Firm f, InspectView view)
        {
            // TRANSLATORS: A text in the firm inspector, beside the money icon. Short text: keep the translation short too
            view.Section(IconKind.Money, Translations.T("Accounts"));
            // TRANSLATORS: A text in the firm inspector. Short text: keep the translation short too
            // Last month's profit has its why glyph (#664): what came in and went out, and what held it back.
            Accounts(Translations.T("Last month"), f.LastMonth, view)
                .Add(WhyCard.Glyph(() => Core.Explain.WhyBuilders.Profit(f.LastMonth, ProfitCauses(economy, f)), HudSlot.Selected));
            Accounts(Translations.T("This month so far"), f.ThisMonth, view);
            // TRANSLATORS: "Debt: {0}": A row in a panel in the firm inspector, beside the savings icon. {0} is an amount of money | "Cash: {0}": A row in a panel in the firm inspector, beside the savings icon. {0} is an amount of money
            view.Row(IconKind.Savings, f.Cash < 0 ? Translations.T("Debt: {0}", DisplayUnits.Money(-f.Cash / 100.0)) : Translations.T("Cash: {0}", DisplayUnits.Money(f.Cash / 100.0)),
                null, f.Cash < 0 ? FactTone.Bad : FactTone.Normal);
            if (f.TaxReliefBp > 0 && f.TaxReliefUntilMs > economy.NowMs)
            {
                // TRANSLATORS: A row in a panel in the firm inspector, beside the tax icon. {0} is a percentage
                view.Row(IconKind.Tax, Translations.T("Tax relief: {0} off its business taxes", DisplayUnits.Permille(f.TaxReliefBp / 10)),
                    // TRANSLATORS: A row in a panel in the firm inspector, beside the tax icon. {0} is the day
                    Translations.T("Granted when it was founded, until {0}", GameDates.Day(f.TaxReliefUntilMs)), FactTone.Good);
            }

            // Premises.
            if (economy.Services.Sites.TryGetSite(f.SiteId, out FirmSite site))
            {
                // TRANSLATORS: A row in a panel in the firm inspector, beside the building icon. {0} is an area; {1} is an amount of money
                view.Row(IconKind.Building, Translations.T("Premises: {0}, rent {1} a month", DisplayUnits.Area(f.FloorAreaM2), DisplayUnits.Money(site.MonthlyRentCents / 100.0)),
                    // TRANSLATORS: A row in a panel in the firm inspector, beside the building icon. {0} is an amount of money
                    site.AssessedValueCents > 0 ? Translations.T("Assessed at {0}", DisplayUnits.Money(site.AssessedValueCents / 100.0)) : null);
            }
            else if (f.HasPremises)
            {
                // TRANSLATORS: A row in a panel in the firm inspector, beside the building icon. {0} is an area
                view.Row(IconKind.Building, Translations.T("Premises: {0}", DisplayUnits.Area(f.FloorAreaM2)));
            }
        }

        static VisualElement Accounts(string when, in FirmAccounts a, InspectView view)
        {
            long profit = a.Profit;
            return view.Row(profit < 0 ? IconKind.Expense : IconKind.Income,
                // TRANSLATORS: "{0}: {1} loss": A row in a panel in the firm inspector, beside the expense icon. {0} is the when; {1} is an amount of money | "{0}: {1} profit": A row in a panel in the firm inspector, beside the expense icon. {0} is the when; {1} is an amount of money
                profit < 0 ? Translations.T("{0}: {1} loss", when, DisplayUnits.Money(-profit / 100.0)) : Translations.T("{0}: {1} profit", when, DisplayUnits.Money(profit / 100.0)),
                // TRANSLATORS: A row in a panel in the firm inspector, beside the expense icon. {0} is an amount of money; {1} is an amount of money; {2} is an amount of money; {3} is an amount of money; {4} is an amount of money; {5} is an amount of money; {6} is an amount of money
                Translations.T("Sales {0}, exports {1}\nInputs {2}, freight {3}, wages {4}, rent {5}, taxes {6}",
                    DisplayUnits.Money(a.Sales / 100.0), DisplayUnits.Money(a.Exports / 100.0), DisplayUnits.Money(a.Inputs / 100.0), DisplayUnits.Money(a.Freight / 100.0),
                    DisplayUnits.Money(a.Wages / 100.0), DisplayUnits.Money(a.Rent / 100.0), DisplayUnits.Money(a.Taxes / 100.0)),
                FirmFacts.ProfitTone(profit));
        }

        /// <summary>What held the firm back, worst first, for its profit's why card (<see cref="FirmFacts.ProfitCauses"/>).</summary>
        static List<string> ProfitCauses(EconomyWorld economy, Firm f)
        {
            if (economy == null || f.State != FirmState.Active) return new List<string>();
            SiteServices services = economy.Services.Utilities.TryGetServices(f.SiteId, out SiteServices found) ? found : SiteServices.All;
            bool inputsShort = false;
            if (f.Workers > 0 && f.Industry.Kind != IndustryKind.Retail)
            {
                foreach (GoodRate r in f.Industry.Inputs)
                {
                    if (!economy.Catalog.Goods[r.Good].IsService && f.Stock[r.Good] < r.MuKept(f.Workers)) inputsShort = true;
                }
            }

            return FirmFacts.ProfitCauses(f.WorkPermille, FirmFacts.Holdbacks(f.Industry, services), f.Workers, f.TargetWorkers, inputsShort, f.IdleMonths);
        }

        // ---- Goods ----

        static void Goods(EconomyWorld economy, Firm f, InspectView view)
        {
            IReadOnlyList<GoodDef> goods = economy.Catalog.Goods;
            IndustryDef industry = f.Industry;
            int workers = System.Math.Max(1, f.Workers);
            if (industry.Kind == IndustryKind.Retail)
            {
                view.Section(IconKind.Shop, Translations.T("On the shelves"));
                foreach (int g in industry.Sells)
                {
                    GoodDef good = goods[g];
                    long days = FirmFacts.StockTenthsOfDays(f.Stock[g], f.SoldYesterday[g]);
                    // TRANSLATORS: A row in a panel in the firm inspector, beside the package icon. {0} is the t; {1} is the quantity; {2} is an amount of money
                    OnTheWay(economy, f, g, view.Row(IconKind.Package, Translations.T("{0}: {1} in stock, sold at {2}", Translations.T(good.Name), Quantity(f.Stock[g], good), DisplayUnits.Money(f.Price[g] / 100.0)),
                        // TRANSLATORS: A row in a panel in the firm inspector, beside the package icon. {0} is the quantity; {1} is the quantity; {2} is the days text
                        Translations.T("Sold yesterday: {0}; on order: {1}; {2}", Quantity(f.SoldYesterday[g], good), Quantity(f.InTransit[g], good), DaysText(days)),
                        FirmFacts.StockTone(days)));
                }

                return;
            }

            // TRANSLATORS: A text in the firm inspector, beside the factory icon. Short text: keep the translation short too
            view.Section(IconKind.Factory, Translations.T("Makes"));
            foreach (GoodRate r in industry.Outputs)
            {
                GoodDef good = goods[r.Good];
                long daily = r.Mu(workers);
                string tip = good.IsService
                    // TRANSLATORS: A text in the firm inspector. {0} is the quantity
                    ? Translations.T("A service: what is not sold the same day is lost. Sold yesterday: {0}", Quantity(f.SoldYesterday[r.Good], good))
                    // TRANSLATORS: A text in the firm inspector. {0} is the quantity; {1} is the quantity
                    : Translations.T("{0} in stock; sold yesterday: {1}", Quantity(f.Stock[r.Good], good), Quantity(f.SoldYesterday[r.Good], good));
                // TRANSLATORS: A row in a panel in the firm inspector, beside the package icon. {0} is the t; {1} is the quantity; {2} is an amount of money
                view.Row(IconKind.Package, Translations.T("{0}: up to {1} a day, at {2}", Translations.T(good.Name), Quantity(daily, good), DisplayUnits.Money(f.Price[r.Good] / 100.0)), tip);
            }

            if (industry.Inputs.Count == 0)
            {
                return;
            }

            // TRANSLATORS: A text in the firm inspector, beside the import icon. Short text: keep the translation short too
            view.Section(IconKind.Import, Translations.T("Uses"));
            foreach (GoodRate r in industry.Inputs)
            {
                GoodDef good = goods[r.Good];
                long daily = r.Mu(workers);
                if (good.IsService)
                {
                    // TRANSLATORS: A row in a panel in the firm inspector, beside the briefcase icon. {0} is the t; {1} is the quantity
                    view.Row(IconKind.Briefcase, Translations.T("{0}: {1} a day", Translations.T(good.Name), Quantity(daily, good)),
                        Translations.T("A service, bought each day where it is offered"));
                    continue;
                }

                long days = FirmFacts.StockTenthsOfDays(f.Stock[r.Good], daily);
                // TRANSLATORS: A row in a panel in the firm inspector, beside the package icon. {0} is the t; {1} is the quantity; {2} is the days text
                OnTheWay(economy, f, r.Good, view.Row(IconKind.Package, Translations.T("{0}: {1} in stock, {2}", Translations.T(good.Name), Quantity(f.Stock[r.Good], good), DaysText(days)),
                    // TRANSLATORS: A row in a panel in the firm inspector, beside the package icon. {0} is the quantity; {1} is the quantity
                    Translations.T("Uses {0} a day; on order: {1}", Quantity(daily, good), Quantity(f.InTransit[r.Good], good)),
                    FirmFacts.StockTone(days)));
            }
        }

        /// <summary>A small lorry and the days an order of a good is on the way (#1694), at the end of its row; nothing where it comes within the day.</summary>
        static void OnTheWay(EconomyWorld economy, Firm f, int good, VisualElement row)
        {
            int days = f.DeliveryDays[good];
            if (days <= 0) return;
            string tip = FirmFacts.OrdersAhead(days, economy.Tuning.MostDeliveryDays);
            var lorry = new Icon(IconKind.Freight) { tooltip = tip };
            // TRANSLATORS: How long a firm's orders of a good take to come, beside a picture of a lorry. {0} is the count
            Label text = Ui.Raw(Translations.N(days, "{0} day", "{0} days"), "os-tiny", "os-dim");
            text.tooltip = tip;
            row.Add(lorry.Classes("os-icon-spaced"));
            row.Add(text);
        }

        // ---- Suppliers and customers ----

        static void Trade(EconomyWorld economy, Firm f, InspectView view)
        {
            var inbound = new List<Shipment>();
            var outbound = new List<Shipment>();
            economy.ShipmentsOf(f.Id, inbound, outbound);
            view.Section(IconKind.Freight, Translations.T("Deliveries on the way"));
            if (inbound.Count == 0 && outbound.Count == 0)
            {
                view.Note(Translations.T("Nothing on the way to or from it now. Services are bought and sold without deliveries."));
                return;
            }

            Shipments(economy, inbound, true, view);
            Shipments(economy, outbound, false, view);
        }

        static void Shipments(EconomyWorld economy, List<Shipment> shipments, bool toUs, InspectView view)
        {
            for (int i = 0; i < shipments.Count && i < MaxShipmentRows; i++)
            {
                Shipment s = shipments[i];
                GoodDef good = economy.Catalog.Goods[s.Good];
                string other = Party(economy, toUs ? s.FromFirm : s.ToFirm);
                view.Row(toUs ? IconKind.Import : IconKind.Export,
                    // TRANSLATORS: A row in a panel in the firm inspector, beside the import icon. {0} is the quantity; {1} is the t; {2} is the other
                    toUs ? Translations.T("{0} {1} from {2}", Quantity(s.QuantityMu, good), Translations.T(good.Name), other)
                         // TRANSLATORS: A row in a panel in the firm inspector, beside the import icon. {0} is the quantity; {1} is the t; {2} is the other
                         : Translations.T("{0} {1} to {2}", Quantity(s.QuantityMu, good), Translations.T(good.Name), other),
                    // TRANSLATORS: A row in a panel in the firm inspector, beside the import icon. {0} is the day; {1} is a time
                    Translations.T("Sent on {0}, {1}", GameDates.Day(s.DispatchedMs), GameDates.Time(s.DispatchedMs)));
            }

            if (shipments.Count > MaxShipmentRows)
            {
                // TRANSLATORS: A text in the firm inspector. {0} is the count
                view.Note(toUs ? Translations.N(shipments.Count - MaxShipmentRows, "and {0} more delivery coming in", "and {0} more deliveries coming in")
                    // TRANSLATORS: A text in the firm inspector. {0} is the count
                    : Translations.N(shipments.Count - MaxShipmentRows, "and {0} more delivery going out", "and {0} more deliveries going out"));
            }
        }

        /// <summary>Who is at the other end of a delivery: a firm by its industry, or outside the city.</summary>
        static string Party(EconomyWorld economy, int firmId)
        {
            Firm other = firmId >= 0 ? economy.FirmById(firmId) : null;
            return other?.Industry != null ? Translations.T(other.Industry.Name) : Translations.T("outside the city");
        }

        // ---- Helpers ----

        /// <summary>An amount in milli-units, with the good's unit.</summary>
        static string Quantity(long mu, GoodDef good) =>
            Translations.T("{0} {1}", DisplayUnits.GoodsAmount(mu), good.Unit);

        static string DaysText(long tenths) =>
            // TRANSLATORS: A text in the firm inspector. {0} is a number
            tenths < 0 ? Translations.T("none used lately") : Translations.T("enough for {0} days", DisplayUnits.Number(tenths / 10.0, "0.#"));

        static void Link(VisualElement row, System.Action open)
        {
            row.Add(new Icon(IconKind.Next).Classes("os-lead-sm"));
            row.RegisterCallback<ClickEvent>(_ => open());
        }

        static void OpenBuilding(Entity building)
        {
            InspectPanel panel = Object.FindAnyObjectByType<InspectPanel>();
            if (panel != null) panel.Show(BuildingInspector.Instance, new InspectTarget(building));
        }

        static string BuildingName(EntityManager em, Entity building)
        {
            Building b = em.GetComponentData<Building>(building);
            ZoneRules zone = ZoneCatalog.FromValue(b.Zone);
            // TRANSLATORS: A text in the firm inspector. Short text: keep the translation short too
            return zone != null ? Translations.T(zone.Name) : Translations.T("Building");
        }

        static long CalendarNow(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(typeof(SimClock));
            return query.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
        }

        static IconKind KindIcon(IndustryKind kind) => kind switch
        {
            IndustryKind.Retail => IconKind.Shop,
            IndustryKind.Office => IconKind.Briefcase,
            IndustryKind.Service => IconKind.Handshake,
            _ => IconKind.Factory,
        };

        static IconKind HoldbackIcon(string english) => english switch
        {
            "No power at its premises" => IconKind.Electric,
            "No water at its premises" => IconKind.Water,
            "Broadband slower than businesses expect" => IconKind.Fibre,
            _ => IconKind.Rain,
        };
    }
}
