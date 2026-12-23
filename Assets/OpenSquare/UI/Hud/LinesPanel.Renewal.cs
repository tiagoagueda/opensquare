using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Auto-replace of worn vehicles in the lines panel's fleet view (issue
    /// #719): for each type the company on show owns, keep its worn vehicles,
    /// or replace them with a model that fits (the same one new, or another).
    /// The rule is the fleet's, so it holds on every line of that company.
    /// </summary>
    public sealed partial class LinesPanel
    {
        int m_ShownRenewals = 17;

        /// <summary>The rules of the fleet on show: the city's own company's, or a concessionaire's (issue #1412).</summary>
        IReadOnlyDictionary<string, string> ShownRenewals(TransportSystem transport) =>
            m_FleetOperator == null ? transport.Fleet.Renewals : CompanyTerms.Current.RenewalsOf(m_FleetOperator);

        /// <summary>Whether the auto-replace rules changed while the fleet view shows.</summary>
        bool RenewalsChanged()
        {
            if (!m_ShowFleet) return false;
            int hash = 17;
            TransportSystem transport = Transport();
            if (transport != null)
            {
                foreach (KeyValuePair<string, string> rule in ShownRenewals(transport))
                {
                    hash = hash * 31 + rule.Key.GetHashCode();
                    hash = hash * 31 + rule.Value.GetHashCode();
                }
            }

            if (hash == m_ShownRenewals) return false;
            m_ShownRenewals = hash;
            return true;
        }

        /// <summary>Rows for the rules of types the company owns none of any more, so they can still be seen and changed.</summary>
        void BuildOtherRenewals(TransportSystem transport, ICollection<string> owned, long? today)
        {
            foreach (KeyValuePair<string, string> rule in ShownRenewals(transport))
            {
                TransitVehicleType from = TransitVehicleCatalog.Type(rule.Key);
                if (from != null && !owned.Contains(rule.Key)) BuildRenewal(transport, from, today);
            }
        }

        /// <summary>What replaces one type's worn vehicles: keep them, or a model.</summary>
        void BuildRenewal(TransportSystem transport, TransitVehicleType from, long? today)
        {
            string fromId = from.Id;
            string owner = m_FleetOperator;
            ShownRenewals(transport).TryGetValue(fromId, out string chosen);
            var row = Ui.Box("os-row", "os-lines-section");
            row.style.flexWrap = Wrap.Wrap;
            var worn = Ui.Box("os-row", "os-lines-stat");
            worn.Add(new Icon(IconKind.LineLoop).Classes("os-lead-sm"));
            worn.Add(Ui.Raw(DisplayUnits.Height(from.LengthMetres), "os-vehicle-card-small"));
            worn.tooltip = owner == null
                // TRANSLATORS: A tooltip in the lines panel. {0} is a vehicle's name
                ? Translations.T("Worn {0} (past their service life, or in poor condition): what replaces them, on every line of the city's company", Translations.T(from.Name))
                // TRANSLATORS: A tooltip in the lines panel, for a bus company's player. {0} is a vehicle's name
                : Translations.T("Worn {0} (past their service life, or in poor condition): what replaces them, on every line of your company, while its cash pays for it", Translations.T(from.Name));
            row.Add(worn);
            row.Add(Toggle(IconKind.Ban, "Keep worn vehicles: no automatic replacement", chosen == null,
                () => CommandQueue.Enqueue(new SetFleetRenewalCommand(fromId, null, owner))));

            foreach (TransitVehicleType to in TransitVehicleCatalog.ChoicesForLine(from))   // at its gauge (#1315)
            {
                bool on = to.Id == chosen;
                // The chosen model stays listed once off the market (nothing is replaced until another is chosen).
                if (!TransportEditor.MixFits(from, to) || (!on && !OnSale(to, today))) continue;

                string toId = to.Id;
                var button = new Button(() => CommandQueue.Enqueue(new SetFleetRenewalCommand(fromId, toId, owner)));
                button.AddToClassList("os-row");
                button.EnableInClassList("os-on", on);
                button.Add(new Icon(ModeIcon(to)).Classes("os-icon-sm"));
                if (to.IsElectric) button.Add(new Icon(IconKind.Electric).Classes("os-icon-sm"));
                button.Add(Ui.Raw(DisplayUnits.StripWidth(to.LengthMetres), "os-vehicle-card-small"));
                Hud.MarkCustomVehicle(button, toId); // M13 w3 B4
                // TRANSLATORS: A tooltip in the lines panel. {0} is the t; {1} is the t; {2} is the capacity
                button.tooltip = Translations.T("Replace worn {0} with a new {1}, {2} places each", Translations.T(from.Name), Translations.T(to.Name), to.Capacity);
                row.Add(button);
            }

            m_Detail.Add(row);
        }
    }
}
