using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Presentation.Tools;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The button by the tool's hint (issue #608): while a tool has drawn or
    /// placed something that is the state's to build
    /// (<see cref="StateAsks"/>), "Ask the state to build this" sends the
    /// matching lobbying command. Once asked it goes, and the request's
    /// card opens (<see cref="StateRequestInspector"/>), which follows it.
    /// The coin beside it (issue #829) is the share of the cost the city
    /// offers to pay: each click the next of
    /// <see cref="PoliticsWorld.OfferedSharesBp"/> (none, 10, 25, 50 %).
    /// </summary>
    public static class StateAskHud
    {
        public static VisualElement Build()
        {
            var row = Ui.Box("os-row", "os-hidden");
            row.style.justifyContent = Justify.Center;
            StateAsks.Draft sent = null;
            var button = new Button(() =>
            {
                StateAsks.Draft draft = StateAsks.Current;
                if (draft == null || StateAsks.Pending(StateAsks.RequestFor(draft))) return;
                SentCommands.Send(draft.Ask(StateAsks.ShareBp));
                sent = draft;
            });
            button.AddToClassList("os-row");
            button.name = "state.ask"; // for scripted runs (-osuiscript)

            // A line asked of the state (#893): a train, its words on mouse-over, and no share (the state pays it all).
            VisualElement lineIcon = new Icon(IconKind.Train).Classes("os-lead-sm");
            button.Add(lineIcon);
            // A label of its own: a button with something in it is as big as that, and not as its own text.
            Label words = Ui.Text("Ask the state to build this");
            button.Add(words);

            Label shareText = Ui.Raw(string.Empty);
            Button share = new Button(() => StateAsks.ShareBp = PoliticsWorld.NextOfferedShareBp(StateAsks.ShareBp));
            share.AddToClassList("os-row");
            share.name = "state.ask.share";
            share.Add(new Icon(IconKind.Money).Classes("os-lead-sm"));
            share.Add(shareText);
            row.Add(share);
            row.Add(button);

            void Refresh()
            {
                StateAsks.Draft draft = StateAsks.Current;
                if (draft == null)
                {
                    row.SetShown(false);
                    sent = null;
                    return;
                }

                // Once asked and while the state has it, or once it has granted it, there is nothing to press (#2116).
                LobbyRequest r = StateAsks.RequestFor(draft);
                row.SetShown(!StateAsks.Pending(r));
                bool line = draft.Kind == LobbyKind.Line;
                words.SetShown(!line);
                lineIcon.SetShown(line);
                button.tooltip = r != null ? Translations.T(PoliticsWorld.LobbyStatus(r)) // refused: how the last one stands
                    : line ? Translations.T("Ask the state to run this line: it buys the trains, pays to run them and keeps the fares.") : null;
                share.SetShown(!draft.CityPaysAll && !line);   // the city pays all of a woodland permit's fee (M13 wave 3); the state all of a line
                // TRANSLATORS: A label in the state ask hud. {0} is the share bp
                shareText.text = Translations.T("{0} %", StateAsks.ShareBp / 100);
                share.tooltip = Translations.T("The share of the cost the city offers to pay: the more, the likelier the state agrees. The city pays it if the state does. Click for another.");
                if (sent == draft && r != null)
                {
                    sent = null;
                    StateRequestInspector.Open(r.Id);
                }
            }

            row.schedule.Execute(Refresh).Every(200);
            return row;
        }
    }
}
