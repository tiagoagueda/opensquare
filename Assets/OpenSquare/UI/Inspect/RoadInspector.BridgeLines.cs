using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// What a bridge carries under its deck, on its card (#1765): the tunnel card's pictograms, one for each utility line,
    /// lit for those that run over it. A click lays a line or takes it out (<see cref="SetBridgeLineCommand"/>), which is
    /// works with a lane closed; name, price and days, or why it cannot be, are on mouse-over. On a bridge with two decks it
    /// is the deck of the road or track clicked on.
    /// </summary>
    public sealed partial class RoadInspector
    {
        void FillBridgeLines(EntityManager em, BridgeOperations.Bridge bridge, Entity segment, long nowMs, float3 at, InspectView view, InspectTarget shown)
        {
            List<BridgeOperations.Piece> deck = BridgeOperations.DeckOf(em, bridge, segment);
            BoreLineSet carried = BridgeOperations.LinesOf(deck), laying = BridgeOperations.LinesBeingLaid(deck);
            bool editor = GameSession.IsScenarioEditor, asState = GovernanceSession.LocalMay(Permissions.StateGrid);
            VisualElement row = ButtonRow();
            foreach (BoreLine each in BoreLines.All)
            {
                BoreLine line = each;
                bool has = carried.Has(line);
                if (!has && !BoreLines.Offered(line)) continue;
                string problem = SetBridgeLineCommand.Check(em, bridge, deck, line, !has, editor, asState, out long cents, out int days);
                Button b = GlyphButton(BoreLines.Icon(line), () => SendTunnel(shown, new SetBridgeLineCommand(at, line, !has) { AsState = asState }));
                b.SetSelected(has);
                b.SetEnabled(problem == null);
                string name = Translations.T(BoreLines.Name(line));
                b.tooltip = laying.Has(line)
                    ? Translations.T("{0}: being laid, {1} days left. It carries nothing until the works are done.", name, BridgeOperations.LineDaysLeft(em, deck, nowMs))
                    : problem != null ? Translations.T("{0}. {1}", name, Translations.T(problem))
                    : BridgeLineOffer(has, name, Cents(cents), days, BridgeOperations.ClosesOneLane(deck));
                row.Add(b);
            }

            if (row.childCount == 0) return;
            // TRANSLATORS: A row on a bridge's card, above the pictograms of the utility lines that hang under it. Short text: keep the translation short too
            view.Row(IconKind.Utilities, Translations.T("Lines under the deck"));
            view.Add(row);
            if (bridge.MovableSpans > 0) view.Note(Translations.T(BridgeLines.UnderChannel));
            if (m_Sent is SetBridgeLineCommand && m_SentFor.Same(shown) && SentCommands.Result(m_Sent) is SetBridgeLineCommand sent && sent.Refusal != null)
            {
                view.Note(Translations.T(sent.Refusal));
            }
        }

        /// <summary>What a click on a line would do, its price first, its days and what they close: on the card and in the console.</summary>
        internal static string BridgeLineOffer(bool has, string name, string price, int days, bool oneLane)
        {
            // Works that take no time (the scenario editor): done at once, nothing closes.
            if (days <= 0)
            {
                return has
                    // TRANSLATORS: Tooltip of a utility line a bridge carries, on its card, and console output. {0} is the line, such as "Water main"; {1} is an amount of money
                    ? Translations.T("{0}: runs over the bridge. Take it out for {1}.", name, price)
                    // TRANSLATORS: Tooltip of a utility line a bridge could carry, on its card, and console output. {0} is the line, such as "Water main"; {1} is an amount of money
                    : Translations.T("{0}: lay it over the bridge for {1}.", name, price);
            }

            return (has
                // TRANSLATORS: Tooltip of a utility line a bridge carries, on its card, and console output: taking it out is works. {0} is the line, such as "Water main"; {1} is an amount of money; {2} is a number of days
                ? Translations.T("{0}: runs over the bridge. Take it out for {1}, {2} days.", name, price, days)
                // TRANSLATORS: Tooltip of a utility line a bridge could carry, on its card, and console output: laying it is works. {0} is the line, such as "Water main"; {1} is an amount of money; {2} is a number of days
                : Translations.T("{0}: lay it over the bridge for {1}, {2} days.", name, price, days))
                + " " + Translations.T(BridgeLines.WorksNote(oneLane));
        }
    }
}
