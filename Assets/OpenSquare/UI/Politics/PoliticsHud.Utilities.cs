using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Utilities;
using OpenSquare.UI.Economy;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    // The utility company's own panels (issue #1412), under its card in the companies tab, for its player only: a row for
    // each contract (the network's upkeep, what the company says about another term; a project's fee against what it costs
    // to run) and a row for each network it may bid to build facilities for (its term and margin). Pictures and figures;
    // what they are on mouse-over.
    public sealed partial class PoliticsHud
    {
        /// <summary>A step of a bid's margin, basis points.</summary>
        const int BidMarginStepBp = 500;

        static readonly (ConcessionUpkeep level, IconKind icon, string tooltip)[] s_Upkeep =
        {
            (ConcessionUpkeep.Lean, IconKind.Savings, Translations.Mark("Lean upkeep: three fifths of the cost, but the network wears out, and a worn one interrupts customers")),
            (ConcessionUpkeep.Standard, IconKind.Check, Translations.Mark("Standard upkeep: what the network needs; a worn one slowly mends")),
            (ConcessionUpkeep.Thorough, IconKind.Construction, Translations.Mark("Thorough upkeep: half as dear again, and a worn network mends six times as fast")),
        };

        void UtilityCompanyPanels(VisualElement into, OrganisationDefinition org)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            List<UtilityLayer> layers = Enum.GetValues(typeof(UtilityLayer)).Cast<UtilityLayer>()
                .Where(l => org.OwnsKey(Owners.UtilityConcession(CommandOwners.LayerKey(l)))).ToList();
            if (layers.Count == 0) return;
            long now = ConcessionContracts.Now(em) ?? 0;
            foreach (ConcessionContract c in ConcessionContracts.All(em))
            {
                if (!c.Outside && layers.Contains(c.Layer)) into.Add(ContractRow(em, c, now));
            }

            foreach (UtilityLayer layer in layers)
            {
                UtilityLayerRule rule = UtilityRules.Current.Layer(layer);
                if (rule == null || rule.Owner != UtilityOwner.Municipal || !rule.ConcessionAllowed || UtilityEditor.OperatorOf(em, layer) == UtilityOperator.Concession) continue;
                if (UtilityCatalog.Facilities.Any(f => f.Layer == layer && f.CostCents > 0 && !f.SolarSite)) into.Add(BidRow(layer));
            }
        }

        VisualElement ContractRow(EntityManager em, ConcessionContract c, long now)
        {
            var row = Ui.Box("os-row", "os-politics-stats");
            string name = Translations.T(UtilityConcessions.LayerName(c.Layer)); // i18n-ignore: marked in LayerName
            Entity facility = c.IsProject ? ConcessionContracts.FacilityOf(em, c.Facility) : Entity.Null;
            if (facility != Entity.Null)
            {
                name = UtilityCatalog.Facility(em.GetComponentData<UtilityFacility>(facility).Type.ToString())?.ShownName ?? name;
            }

            var icon = new Icon(ConcessionsView.IconOf(c.Layer));
            icon.tooltip = name;
            row.Add(icon);
            long left = UtilityConcessions.MonthsLeft(c, now);
            // TRANSLATORS: "{0} year": beside a calendar icon in the companies tab. {0} is the count | "{0} month": beside a calendar icon in the companies tab. {0} is the count
            string years = left >= 12 ? Translations.N(left / 12, "{0} year", "{0} years") : Translations.N(left, "{0} month", "{0} months");
            row.Add(CompanyStat(IconKind.Calendar, years, UtilityConcessions.WillRenew(c)
                ? Translations.T("Left of the contract; the town renews it at the end")
                : Translations.T("Left of the contract")));
            if (c.IsProject)
            {
                row.Add(CompanyStat(IconKind.Income, Euros(c.FeeCents), Translations.T("The town's fee a month")));
                row.Add(CompanyStat(IconKind.Expense, Euros(UtilityConcessionSystem.ProjectCostCents(em, c.Facility)), Translations.T("Its upkeep and staff a month")));
                return row;
            }

            row.Add(CompanyStat(c.LastServedBp < c.ServiceTargetBp ? IconKind.Warning : IconKind.Residents, Percent(c.LastServedBp),
                // TRANSLATORS: A tooltip in the companies tab. {0} is a percentage
                Translations.T("Customers served last month; the contract asks for {0}", Percent(c.ServiceTargetBp))));
            row.Add(CompanyStat(c.ConditionBp < UtilityConcessions.FaultsBelowBp ? IconKind.Warning : IconKind.Utilities, Percent(c.ConditionBp),
                // TRANSLATORS: A tooltip in the companies tab. {0} is a percentage
                Translations.T("The network's condition; below {0}, faults interrupt customers", Percent(UtilityConcessions.FaultsBelowBp))));

            UtilityLayer layer = c.Layer;
            foreach ((ConcessionUpkeep level, IconKind picture, string tip) in s_Upkeep)
            {
                ConcessionUpkeep to = level;
                row.Add(CompanyToggle(picture, Translations.T(tip), c.Upkeep == level, () => Act(new SetConcessionUpkeepCommand(layer, to))));
            }

            bool asks = c.Stance == ConcessionStance.Asks, declines = c.Stance == ConcessionStance.Declines;
            Button ask = CompanyToggle(IconKind.Handshake,
                asks ? Translations.T("You asked the town to renew the contract. Click to withdraw") : Translations.T("Ask the town to renew the contract when it ends"),
                asks, () => Act(new SetConcessionStanceCommand(layer, asks ? ConcessionStance.Open : ConcessionStance.Asks)));
            ask.SetEnabled(asks || UtilityConcessions.MayRenew(c));
            row.Add(ask);
            row.Add(CompanyToggle(IconKind.Resign,
                declines ? Translations.T("The contract will end, whatever the town chooses. Click to leave it open") : Translations.T("Give the network back when the contract ends"),
                declines, () => Act(new SetConcessionStanceCommand(layer, declines ? ConcessionStance.Open : ConcessionStance.Declines))));
            return row;
        }

        VisualElement BidRow(UtilityLayer layer)
        {
            var row = Ui.Box("os-row", "os-politics-stats");
            var icon = new Icon(ConcessionsView.IconOf(layer));
            icon.tooltip = Translations.T(UtilityConcessions.LayerName(layer)); // i18n-ignore: marked in LayerName
            row.Add(icon);
            ProjectBidTerms? standing = CompanyTerms.Current.BidOn(CommandOwners.LayerKey(layer));
            ConcessionTerms rules = UtilityRules.Current.Concessions;
            ProjectBidTerms bid = standing ?? new ProjectBidTerms
            {
                TermYears = Math.Max(1, Math.Min(ProjectBidTerms.MaxYears, rules.ProjectTermYears)),
                MarginBp = Math.Max(0, Math.Min(ProjectBidTerms.MaxMarginBp, rules.ProjectMarginBp)),
            };
            row.Add(CompanyToggle(IconKind.Gavel,
                standing.HasValue
                    ? Translations.T("You bid to build and run what the town cannot pay for here, while your cash covers it. Click to stop")
                    : Translations.T("Bid to build and run what the town cannot pay for here"),
                standing.HasValue, () => Act(new SetProjectBidCommand(layer, standing.HasValue ? 0 : bid.TermYears, standing.HasValue ? 0 : bid.MarginBp))));
            if (!standing.HasValue) return row;

            void Send(int termYears, int marginBp) => Act(new SetProjectBidCommand(layer,
                Math.Max(1, Math.Min(ProjectBidTerms.MaxYears, termYears)), Math.Max(0, Math.Min(ProjectBidTerms.MaxMarginBp, marginBp))));
            row.Add(Ui.IconButton(IconKind.Minus, "A shorter term", () => Send(bid.TermYears - 1, bid.MarginBp)));
            // TRANSLATORS: Beside a calendar icon in the companies tab. {0} is the count
            row.Add(CompanyStat(IconKind.Calendar, Translations.N(bid.TermYears, "{0} year", "{0} years"), Translations.T("The term you ask for")));
            row.Add(Ui.IconButton(IconKind.Plus, "A longer term", () => Send(bid.TermYears + 1, bid.MarginBp)));
            row.Add(Ui.IconButton(IconKind.Minus, "Ask for less", () => Send(bid.TermYears, bid.MarginBp - BidMarginStepBp)));
            row.Add(CompanyStat(IconKind.Income, Percent(bid.MarginBp), Translations.T("What you ask for above the building price, over the whole term: it pays for upkeep, staff and your profit")));
            row.Add(Ui.IconButton(IconKind.Plus, "Ask for more", () => Send(bid.TermYears, bid.MarginBp + BidMarginStepBp)));
            return row;
        }

        /// <summary>A picture button that shows whether it is on; <paramref name="tooltip"/> is translated.</summary>
        static Button CompanyToggle(IconKind icon, string tooltip, bool on, Action clicked)
        {
            var button = new Button(clicked);
            button.AddToClassList("os-icon-button");
            button.EnableInClassList("os-on", on);
            button.Add(new Icon(icon));
            button.tooltip = tooltip;
            return button;
        }
    }
}
