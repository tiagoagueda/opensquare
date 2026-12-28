using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// What a tunnel carries besides its traffic, on its card (#1745): one pictogram for each utility line, lit for those
    /// that run through it. A click lays a line in the standing tunnel or takes it out (<see cref="SetTunnelLineCommand"/>),
    /// which is works; the name, the price, the days and what they do to the traffic are on the tooltip, as for its
    /// sidewalks, or why it cannot be, and whether it lies under a sidewalk. A line being laid is greyed until its works end.
    /// </summary>
    public sealed partial class RoadInspector
    {
        void FillTunnelLines(EntityManager em, TunnelOperationsSystem.Tunnel tunnel, float3 at, InspectView view, InspectTarget shown, string whose)
        {
            BoreLineSet carried = TunnelOperationsSystem.LinesOf(em, tunnel), laying = TunnelOperationsSystem.LinesBeingLaid(em, tunnel);
            bool editor = GameSession.IsScenarioEditor, asState = TunnelOwner.Of(em, tunnel).AsState(GovernanceSession.LocalMay(Permissions.StateGrid));
            bool half = TunnelOperationsSystem.HalfOpen(em, tunnel.Whole ?? tunnel);
            long nowMs = NowMs(em);
            VisualElement row = ButtonRow();
            foreach (BoreLine each in BoreLines.All)
            {
                BoreLine line = each;
                bool has = carried.Has(line);
                if (!has && !BoreLines.Offered(line)) continue;
                string problem = SetTunnelLineCommand.Check(em, tunnel, line, !has, editor, asState, out long cents, out int days, out BoreLineWorks works) ?? whose;
                Button b = GlyphButton(BoreLines.Icon(line), () => SendTunnel(shown, new SetTunnelLineCommand(at, line, !has) { AsState = asState }));
                b.SetSelected(has);
                b.SetEnabled(problem == null);
                string name = Translations.T(BoreLines.Name(line));
                if (laying.Has(line))
                {
                    // TRANSLATORS: Tooltip of a utility line on a tunnel's card while works lay it: the line carries nothing yet. {0} is the line, such as "Water main"; {1} is a number of days
                    b.tooltip = Translations.T("{0}: being laid, {1} days left. It carries nothing until the works are done.", name, TunnelOperationsSystem.LineDaysLeft(em, tunnel, line, nowMs));
                }
                else if (problem != null)
                {
                    // TRANSLATORS: Tooltip of a utility line on a tunnel's card that cannot be laid or taken out. {0} is the line, such as "Water main"; {1} is the reason, a sentence
                    b.tooltip = Translations.T("{0}. {1}", name, Translations.T(problem));
                }
                else if (days <= 0)
                {
                    // Works that take no time (the scenario editor): done at once, nothing closes.
                    b.tooltip = has
                        // TRANSLATORS: Tooltip of a utility line a tunnel carries, on its card. {0} is the line, such as "Water main"; {1} is an amount of money
                        ? Translations.T("{0}: runs through the tunnel. Take it out for {1}.", name, Cents(cents))
                        // TRANSLATORS: Tooltip of a utility line a tunnel could carry, on its card. {0} is the line, such as "Water main"; {1} is an amount of money
                        : Translations.T("{0}: lay it through the tunnel for {1}.", name, Cents(cents));
                }
                else
                {
                    b.tooltip = (has
                        // TRANSLATORS: Tooltip of a utility line a tunnel carries, on its card: taking it out is works. {0} is the line, such as "Water main"; {1} is an amount of money; {2} is a number of days
                        ? Translations.T("{0}: runs through the tunnel. Take it out for {1}, {2} days.", name, Cents(cents), days)
                        // TRANSLATORS: Tooltip of a utility line a tunnel could carry, on its card: laying it is works. {0} is the line, such as "Water main"; {1} is an amount of money; {2} is a number of days
                        : Translations.T("{0}: lay it through the tunnel for {1}, {2} days.", name, Cents(cents), days))
                        + " " + Translations.T(BoreLines.WorksNote(works, half));
                }

                // Its price is 0 where it is the state's own work: said, so the 0 is not read as free for all.
                if (problem == null && !laying.Has(line) && BoreLines.StatePays(line, asState, editor)) b.tooltip += " " + Translations.T(BoreLines.StatePaysNote);
                // In the trench under a sidewalk: said for the line that lies there, and for the one that would.
                if (problem == null && TunnelOperationsSystem.LineUnderSidewalk(em, tunnel, line)) b.tooltip += " " + Translations.T(BoreLines.UnderSidewalkNote(line));
                row.Add(b);
            }

            if (row.childCount == 0) return;
            // TRANSLATORS: A row on a tunnel's card, above the pictograms of the utility lines that run through it. Short text: keep the translation short too
            view.Row(IconKind.Utilities, Translations.T("Lines through the tunnel"));
            view.Add(row);
        }
    }
}
