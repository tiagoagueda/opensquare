using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The lines panel for a bus concessionaire and for the town that hired
    /// it (issue #1412): whose fleet the fleet view shows, and which command
    /// a change of a line's timetable or vehicles is. For the company's own
    /// player it is the line's, held to the town's contract
    /// (<see cref="LineContracts"/>); for the town, while somebody plays the
    /// company, it is a new contract.
    /// </summary>
    public sealed partial class LinesPanel
    {
        /// <summary>The operator whose fleet is on show; null for the city's own company.</summary>
        string m_FleetOperator;

        /// <summary>The fleets this machine's player runs: null for the city's own company's, and each operator of a company of theirs. Never empty.</summary>
        static List<string> FleetOperators()
        {
            var list = new List<string>();
            GovernanceState state = GovernanceSession.Current;
            if (state != null)
            {
                foreach (TransitOperator op in TransitRules.Current.Operators)
                {
                    if (op.Kind is OperatorKind.Concession or OperatorKind.Commercial && IsMine(state, CompanyRoutes.OfOperator(state.Definition, op.Id))) list.Add(op.Id);
                }
            }

            if (list.Count == 0 || state.AllowsOn(GovernanceSession.LocalPlayer, Permissions.TransportLines, GovernedPlace.Anywhere, Owners.TransitOperator(TransitOperator.MunicipalId)))
            {
                list.Insert(0, null);
            }

            return list;
        }

        /// <summary>Whether this machine's player holds or runs an office of <paramref name="company"/>.</summary>
        static bool IsMine(GovernanceState state, OrganisationDefinition company) =>
            company != null && state.OrganisationsOf(GovernanceSession.LocalPlayer).Any(o => o.Id == company.Id);

        /// <summary>Whether <paramref name="number"/> is a line another player's company runs under the town's contract: a change to it is a new contract.</summary>
        static bool UnderContract(EntityManager em, int number)
        {
            OrganisationDefinition company = LineContracts.PlayedBy(em, number);
            return company != null && !IsMine(GovernanceSession.Current, company);
        }

        /// <summary>A button per fleet, when the player runs more than one.</summary>
        void BuildFleetOperators(List<string> operators)
        {
            if (operators.Count < 2) return;
            var row = Ui.Box("os-row", "os-lines-section");
            foreach (string id in operators)
            {
                string key = id;
                var button = new Button(() =>
                {
                    m_FleetOperator = key;
                    m_BuySent = null;
                    m_ShownVersion = uint.MaxValue;
                });
                button.name = "lines.fleet." + (key ?? TransitOperator.MunicipalId); // for scripted runs
                button.AddToClassList("os-icon-button");
                button.EnableInClassList("os-on", key == m_FleetOperator);
                button.Add(new Icon(key == null ? IconKind.Mayor : IconKind.Briefcase));
                button.tooltip = key == null
                    ? Translations.T("The city's own company")
                    : Translations.T(TransitRules.Current.Operator(key)?.Name ?? key); // i18n-ignore: the ruleset's names are translated by their package
                row.Add(button);
            }

            m_Detail.Add(row);
        }

        /// <summary>Changes the vehicles on a line: the company's own choice, or the town's new contract.</summary>
        static void SendBuses(int number, int buses)
        {
            if (TryWorld(out EntityManager em, out _) && UnderContract(em, number)) CommandQueue.Enqueue(new SetLineContractCommand(number, null, buses));
            else CommandQueue.Enqueue(new SetBusLineBusesCommand(number, buses));
        }

        /// <summary>What the contract allows where a period runs, for the company's player; null for anyone else.</summary>
        string ContractNote(int number, ServicePeriod period)
        {
            if (FerryTimetableShown || !TryWorld(out EntityManager em, out _)) return null;
            OrganisationDefinition company = LineContracts.PlayedBy(em, number);
            if (company == null || !IsMine(GovernanceSession.Current, company)) return null;
            LineTerms terms = LineContracts.TermsOf(em, number);
            TransitOperator op = TransitRules.Current.Operator(terms.OperatorId);
            (int shortest, int longest) = LineTerms.Range(terms.Timetable.HeadwayAt(m_Day, period.StartMinute), op.ServiceMarginBp);
            return longest <= 0
                ? Translations.T("The town's contract has no service then.")
                // TRANSLATORS: A line of a tooltip in the lines panel, on a period of the timetable. {0} and {1} are numbers of minutes
                : Translations.T("The town's contract allows every {0} to {1} minutes.",
                    DisplayUnits.Number(shortest / 60.0, "0.#"), DisplayUnits.Number(longest / 60.0, "0.#"));
        }
    }
}
