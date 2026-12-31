using System;
using System.Collections.Generic;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI.Economy
{
    /// <summary>
    /// The concessions tab of the finances (M13 decision 6; docs/UI.md, "Concessions"): one row for
    /// each concession in force, a whole utility network or one project. Pictures first: what it is,
    /// the years left, what it brings in (a network's rent) or costs (a project's fee) a month;
    /// names, dates and sums on mouse-over. Two buttons: buy it back now, at the price on the button's
    /// tooltip (greyed, with the reason, when the city cannot pay); and, for a network, renew it at the
    /// end or let it lapse so the city takes the service back then. A project is the city's at the
    /// end of its term. Reads the world; acts only through commands.
    /// </summary>
    public sealed class ConcessionsView
    {
        public VisualElement Root { get; }

        string m_Stamp;
        string m_Language;

        public ConcessionsView()
        {
            Root = Ui.Box("os-col", "os-concessions");
        }

        /// <summary>Builds the view again when a contract, the month, the balance or the language changed.</summary>
        public void Refresh()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            EntityManager? em = world != null && world.IsCreated ? world.EntityManager : (EntityManager?)null;
            List<ConcessionContract> contracts = em.HasValue ? ConcessionContracts.All(em.Value) : new List<ConcessionContract>();
            long now = em.HasValue ? ConcessionContracts.Now(em.Value) ?? 0 : 0;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            string stamp = Stamp(contracts, GameCalendar.MonthNumber(now), budget);
            if (stamp == m_Stamp && ReferenceEquals(m_Language, Translations.Language)) return;
            m_Stamp = stamp;
            m_Language = Translations.Language;
            Root.Clear();
            if (contracts.Count == 0)
            {
                Root.Add(Ui.Text("No concessions. When the city cannot afford a network's works, a concessionaire can build them: the ways out of \"Can't afford it\" offer it.",
                    "os-dim", "os-wrap"));
                return;
            }

            foreach (ConcessionContract c in contracts) Root.Add(Row(em.Value, c, now, budget));
        }

        static string Stamp(List<ConcessionContract> contracts, long month, MunicipalBudget budget)
        {
            var sb = new StringBuilder();
            sb.Append(month).Append('|').Append(budget?.BalanceCents ?? 0).Append('|').Append(budget?.UnlimitedMoney ?? false).Append('|').Append(SentWait.BuyBack.Pending);
            foreach (ConcessionContract c in contracts)
            {
                sb.Append('|').Append((int)c.Layer).Append(':').Append(c.Facility).Append(':').Append(c.EndsMonth).Append(':').Append(c.NextMonth)
                    .Append(':').Append(c.Renew).Append(':').Append(c.BreachMonths).Append(':').Append(c.LastBillingCents).Append(':').Append((int)c.Stance);
            }

            return sb.ToString();
        }

        static string Money(long cents) => DisplayUnits.Money(cents / 100.0);

        static string MonthAndYear(long monthNumber)
        {
            long year = 1970 + GameCalendar.FloorDiv(monthNumber, 12);
            int month = (int)(monthNumber - (year - 1970) * 12) + 1;
            return GameDates.MonthName(month) + " " + year.ToString(Translations.Culture);
        }

        /// <summary>A bidder's name as shown: the utility company's own (a proper name) for the bid its player made (issue #1412).</summary>
        internal static string BidderShown(int bidder, UtilityLayer layer) =>
            bidder == ConcessionBids.CompanyBidder && CompanyBooks.OfLayer(layer) is OrganisationDefinition company
                ? company.Name
                : Translations.T(ConcessionBids.BidderName(bidder));

        /// <summary>The picture of a network.</summary>
        internal static IconKind IconOf(UtilityLayer layer) => layer switch
        {
            UtilityLayer.PowerGeneration => IconKind.Electric,
            UtilityLayer.PowerTransmission or UtilityLayer.PowerHighVoltage => IconKind.PowerLine,
            UtilityLayer.PowerMediumVoltage => IconKind.Transformer,
            UtilityLayer.PowerLowVoltage => IconKind.Cable,
            UtilityLayer.WaterSources => IconKind.WaterSource,
            UtilityLayer.WaterBulk => IconKind.Pump,
            UtilityLayer.WaterDistribution => IconKind.Water,
            UtilityLayer.SewageCollection => IconKind.Sewage,
            UtilityLayer.SewageTreatment => IconKind.Treatment,
            UtilityLayer.StormDrainage => IconKind.StormDrain,
            UtilityLayer.GasTransmission or UtilityLayer.GasDistribution => IconKind.Gas,
            UtilityLayer.TelecomRadio => IconKind.RadioTower,
            UtilityLayer.TelecomBackbone or UtilityLayer.TelecomAccess => IconKind.Fibre,
            _ => IconKind.DistrictHeat,
        };

        VisualElement Row(EntityManager em, ConcessionContract c, long now, MunicipalBudget budget)
        {
            var row = Ui.Box("os-row", "os-concession-row");
            row.name = "concession." + (c.IsProject ? "project." + c.Facility : c.Layer.ToString().ToLowerInvariant()); // for scripted runs

            // What it is: the network's picture, with the project's mark; its name on mouse-over.
            string name = Translations.T(UtilityConcessions.LayerName(c.Layer));
            Entity facility = ConcessionContracts.FacilityOf(em, c.Facility);
            if (facility != Entity.Null)
            {
                FacilityType type = UtilityCatalog.Facility(em.GetComponentData<UtilityFacility>(facility).Type.ToString());
                if (type != null) name = type.ShownName;
            }

            var what = Ui.Box("os-row", "os-concession-what");
            what.Add(new Icon(IconOf(c.Layer)).Classes("os-lead-lg"));
            if (c.IsProject) what.Add(new Icon(IconKind.Briefcase).Classes("os-icon-sm"));
            what.tooltip = c.IsProject
                ? c.Bidder > 0
                    // TRANSLATORS: A tooltip in the concessions view. {0} is a name; {1} is an amount of money; {2} is the t
                    ? Translations.T("{0}: built and run by {2} for {1}.", name, Money(c.BuiltCents), BidderShown(c.Bidder, c.Layer))
                    // TRANSLATORS: A tooltip in the concessions view. {0} is a name; {1} is an amount of money
                    : Translations.T("{0}: built and run by a concessionaire for {1}.", name, Money(c.BuiltCents))
                // TRANSLATORS: A tooltip in the concessions view. {0} is a name; {1} is the month and year
                : Translations.T("{0}: run by a concessionaire since {1}.", name, MonthAndYear(c.SignedMonth));
            row.Add(what);

            // The years left, and what happens at the end.
            long left = UtilityConcessions.MonthsLeft(c, now);
            string ends = MonthAndYear(c.EndsMonth);
            string end = c.IsProject
                // TRANSLATORS: A text in the concessions view. {0} is the ends
                ? Translations.T("It is the city's from {0}.", ends)
                : UtilityConcessions.WillRenew(c)
                    // TRANSLATORS: A text in the concessions view. {0} is the ends; {1} is the term years
                    ? Translations.T("Renewed in {0} for another {1} years.", ends, c.TermYears)
                    // TRANSLATORS: A text in the concessions view. {0} is the ends
                    : Translations.T("Lapses in {0}: the city takes the service back.", ends);
            // TRANSLATORS: "{0} year": A text in the concessions view, beside the calendar icon. {0} is the count | "{0} month": A text in the concessions view, beside the calendar icon. {0} is the count
            row.Add(Chip(IconKind.Calendar, left >= 12 ? Translations.N(left / 12, "{0} year", "{0} years") : Translations.N(left, "{0} month", "{0} months"), end, left <= 12 && !UtilityConcessions.WillRenew(c)));

            // A month of it: a network's rent in, a project's fee out.
            if (c.IsProject)
            {
                row.Add(Chip(IconKind.Expense, Money(c.FeeCents),
                    // TRANSLATORS: A text in the concessions view, beside the expense icon. {0} is an amount of money; {1} is an amount of money
                    Translations.T("The city pays {0} a month; {1} paid so far.", Money(c.FeeCents), Money(c.FeesPaidCents))));
            }
            else
            {
                // TRANSLATORS: A text in the concessions view. {0} is an amount of money; {1} is an amount of money; {2} is an amount of money
                string rent = Translations.T("Rent {0} last month; {1} rent and {2} penalties paid since it was signed.",
                    Money(UtilityConcessions.LastRentCents(c)), Money(c.RentPaidCents), Money(c.PenaltiesPaidCents));
                row.Add(Chip(IconKind.Income, Money(UtilityConcessions.LastRentCents(c)), rent));
                if (c.BreachMonths > 0)
                {
                    // TRANSLATORS: A text in the concessions view, beside the warning icon. {0} is the count
                    row.Add(Chip(IconKind.Warning, Translations.N(c.BreachMonths, "{0} month", "{0} months"),
                        c.InDefault
                            // TRANSLATORS: A text in the concessions view, beside the warning icon. {0} is the breach months
                            ? Translations.T("In default: below its service standard for {0} months. The city may take it back for nothing.", c.BreachMonths)
                            // TRANSLATORS: A text in the concessions view, beside the warning icon. {0} is the breach months
                            : Translations.T("Below its service standard for {0} months in a row.", c.BreachMonths), bad: true));
                }
            }

            // What its company's player says about another term (issue #1412).
            if (c.Stance != ConcessionStance.Open)
            {
                var stance = new Icon(c.Stance == ConcessionStance.Asks ? IconKind.Handshake : IconKind.Resign);
                stance.tooltip = c.Stance == ConcessionStance.Asks
                    ? Translations.T("The company asks to renew it.")
                    : Translations.T("The company does not want another term.");
                row.Add(stance);
            }

            row.Add(Ui.Box("os-grow"));

            // Renew at the end, or let it lapse (a network only).
            if (!c.IsProject)
            {
                bool renews = UtilityConcessions.WillRenew(c);
                UtilityLayer layer = c.Layer;
                Button renew = SmallButton(IconKind.LineLoop, () => SentCommands.Send(new SetConcessionRenewalCommand(layer, !renews)));
                renew.name = row.name + ".renew";
                renew.EnableInClassList("os-on", renews);
                if (!UtilityConcessions.MayRenew(c))
                {
                    renew.SetEnabled(false);
                    renew.tooltip = c.InDefault
                        ? Translations.T("The concessionaire is in default: its contract cannot be renewed.")
                        : Translations.T("The rules do not let this contract be renewed.");
                }
                else if (c.Stance == ConcessionStance.Declines)
                {
                    renew.SetEnabled(false);
                    renew.tooltip = Translations.T("The company does not want another term.");
                }
                else
                {
                    renew.tooltip = renews
                        // TRANSLATORS: A tooltip in the concessions view. {0} is the ends
                        ? Translations.T("Renewed at the end. Click to let it lapse: the city takes the service back in {0}.", ends)
                        // TRANSLATORS: A tooltip in the concessions view. {0} is the ends; {1} is the term years
                        : Translations.T("Click to renew it at the end, in {0}, for another {1} years.", ends, c.TermYears);
                }

                if (!renews) Tooltips.SetExtra(renew, () => VoteForecasts.Words(w => ConcessionRequests.Renewal(w.PlayerPartyId, layer, c.TermYears, null)));
                row.Add(renew);
            }

            // Buy it back now.
            long price = UtilityConcessions.Compensation(c, now);
            bool canPay = budget == null || price <= 0 || budget.CanAfford(price);
            UtilityLayer of = c.Layer;
            ulong project = c.Facility;
            // In a session it waits for the answer, as the facility inspector's button does (SentWait).
            bool pending = SentWait.BuyBack.Pending;
            Button buy = SmallButton(IconKind.Money, () => SentWait.BuyBack.Send(new BuyBackConcessionCommand(of, project)));
            buy.name = row.name + ".buy-back";
            buy.SetEnabled(canPay && !pending && GovernanceSession.LocalMay(Permissions.UtilitiesOperator));
            buy.tooltip = !canPay
                // TRANSLATORS: A tooltip in the concessions view. {0} is an amount of money
                ? Translations.T("Buying it back costs {0}: the city cannot afford it.", Money(price))
                : pending
                    ? Translations.T("Sent. Waiting for the session to confirm.")
                    : price <= 0
                        ? Translations.T("Take it back now, for nothing.")
                        // TRANSLATORS: A tooltip in the concessions view. {0} is an amount of money
                        : Translations.T("Buy it back now for {0}.", Money(price));
            if (canPay && !pending) Tooltips.SetExtra(buy, () => VoteForecasts.Words(w => ConcessionRequests.BuyBack(w.PlayerPartyId, ConcessionRequests.Name(of), price, null, project)));
            row.Add(buy);
            return row;
        }

        /// <summary>A small picture button; its tooltip is set by the caller, as it changes with the contract.</summary>
        static Button SmallButton(IconKind icon, Action clicked)
        {
            var button = new Button(clicked);
            button.AddToClassList("os-icon-button");
            button.AddToClassList("os-econ-small");
            button.Add(new Icon(icon));
            return button;
        }

        static VisualElement Chip(IconKind icon, string value, string tooltip, bool bad = false)
        {
            var chip = Ui.Box("os-tr-chip");
            chip.EnableInClassList("os-tr-bad", bad);
            chip.Add(new Icon(icon).Classes("os-icon-sm"));
            chip.Add(Ui.Raw(value, "os-tr-chip-value"));
            chip.tooltip = tooltip;
            return chip;
        }
    }
}
