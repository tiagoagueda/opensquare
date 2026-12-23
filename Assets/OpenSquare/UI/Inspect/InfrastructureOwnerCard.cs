using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Whose a terminal or a railway tunnel is, on its card (issue #1414, <see cref="InfrastructureOwners"/>): the company
    /// that owns it, and for whoever decides it, a button for each company to hand it to, or one to take it back.
    /// Nothing where no company owns it and none could.
    /// </summary>
    static class InfrastructureOwnerCard
    {
        public static void Fill(EntityManager em, Entity thing, float3 at, bool tunnel, InspectView view)
        {
            string now = InfrastructureOwners.OwnerOf(em, thing);
            if (now != null)
            {
                // TRANSLATORS: mouse-over on a company's name on the card of a terminal or a railway tunnel it owns. {0} is an amount of money
                view.Row(IconKind.Briefcase, InfrastructureOwners.NameOf(now), Translations.T("Its owner, which pays its upkeep: {0} a year for what is shown here",
                    MunicipalBudget.Money(InfrastructureOwners.UpkeepPerYearCents(em, thing))));
            }

            string needed = new SetInfrastructureOwnerCommand(at, tunnel, null).PermissionIn(em);
            if (!GovernanceSession.AllowsOn(GovernanceSession.LocalPlayer, needed, GovernedPlace.Anywhere, null, out _)) return;
            var buttons = Ui.Box("os-row", "os-inspect-row");
            if (now != null)
            {
                if (CompanyBooks.IsPlayed(CompanyBooks.OfOperator(now))) return;
                buttons.Add(Ui.IconButton(IconKind.Restore, "Take it back: its upkeep is then paid as before", () => CommandQueue.Enqueue(new SetInfrastructureOwnerCommand(at, tunnel, null))));
            }
            else
            {
                foreach (TransitOperator op in TransitRules.Current.Operators)
                {
                    if (op.Kind != OperatorKind.Commercial || CompanyBooks.OfOperator(op.Id) == null) continue;
                    string id = op.Id;
                    Button give = Ui.IconButton(IconKind.Handshake, null, () => CommandQueue.Enqueue(new SetInfrastructureOwnerCommand(at, tunnel, id)));
                    // TRANSLATORS: mouse-over on a button on the card of a terminal or a railway tunnel. {0} is a company's name
                    give.tooltip = Translations.T("Hand it to {0}, which then pays its upkeep", InfrastructureOwners.NameOf(id));
                    buttons.Add(give);
                }
            }

            if (buttons.childCount > 0) view.Add(buttons);
        }
    }
}
