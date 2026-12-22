using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Assets;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The asset card's decks (#823): for each deck of a placed structure that
    /// offers choices, a row of pictures per kind of choice (tracks, gauge,
    /// electrification, power system, road preset), the one it carries lit.
    /// Its name, the upgrade's price or why it is refused show on mouse-over,
    /// before the click; a click sends the upgrade (<see cref="UpgradeAssetDeckCommand"/>).
    /// </summary>
    static class DeckUpgradeCard
    {
        public static bool HasChoices(AssetDefinition def)
        {
            foreach (StructureDeck deck in def.Decks)
            {
                if (deck.HasChoices) return true;
            }

            return false;
        }

        public static void Fill(EntityManager em, PlacedAsset placed, AssetDefinition def, InspectView view)
        {
            if (!HasChoices(def)) return;
            for (int d = 0; d < def.Decks.Count && d < StructureDeck.MaxDecks; d++)
            {
                StructureDeck own = def.Decks[d];
                List<DeckChoiceOptions.Option> options = DeckChoiceOptions.For(own);
                if (options.Count == 0) continue;
                int deck = d;
                int id = placed.Id;
                DeckChoice now = PlacedDeckChoices.Of(em, id, deck);
                StructureDeck chosen = DeckChoices.Applied(own, now);
                // TRANSLATORS: A text in the deck upgrade card, beside the train icon. {0} is a name (of the own)
                view.Section(own.Network == DeckNetwork.Rail ? IconKind.Train : IconKind.Road, Translations.T("Deck {0}", own.Name));

                VisualElement row = null;
                string axis = null;
                foreach (DeckChoiceOptions.Option o in options)
                {
                    DeckChoiceOptions.Option option = o;
                    if (!option.Shown(chosen)) continue;
                    if (row == null || axis != option.Axis)
                    {
                        axis = option.Axis;
                        row = new VisualElement();
                        row.style.flexDirection = FlexDirection.Row;
                        row.style.flexWrap = Wrap.Wrap;
                        view.Add(row);
                    }

                    bool carries = option.Carries(chosen);
                    DeckChoice next = option.Pick(own, now);
                    var button = new Button(() => Upgrade(em, id, deck, next));
                    button.AddToClassList("os-icon-button");
                    button.AddToClassList("os-deck-choice");
                    button.EnableInClassList("os-on", carries);
                    button.Add(new Icon(option.Picture));
                    string label = option.Label?.Invoke(DeckChoices.Applied(own, next));
                    if (!string.IsNullOrEmpty(label)) button.Add(Ui.Raw(label, "os-small"));
                    string name = Translations.T(option.Name);
                    button.tooltip = name;
                    if (!carries)
                    {
                        // The price, or why not, worked out when the pointer comes to it (#632).
                        button.RegisterCallback<PointerEnterEvent>(_ => button.tooltip = Tooltip(em, id, deck, next, name));
                    }

                    row.Add(button);
                }
            }

            view.Note(Translations.T("The structure's drawing stays as it is: only what its decks carry changes."));
        }

        static string Tooltip(EntityManager em, int id, int deck, DeckChoice next, string name)
        {
            string refusal = UpgradeAssetDeckCommand.Preview(em, id, deck, next, out long cents);
            if (refusal != null) return name + "\n" + Translations.T(refusal);
            // TRANSLATORS: A text in the deck upgrade card. {0} is an amount of money
            return cents > 0 ? name + "\n" + Translations.T("Upgrade: {0}", DisplayUnits.Money(cents / 100.0)) : name;
        }

        static void Upgrade(EntityManager em, int id, int deck, DeckChoice next)
        {
            // A refused one says why at once, as its tooltip did, rather than sending a command bound to fail.
            string refusal = UpgradeAssetDeckCommand.Preview(em, id, deck, next, out _);
            if (refusal != null)
            {
                Toasts.Show(Translations.T(refusal));
                return;
            }

            CommandQueue.Enqueue(new UpgradeAssetDeckCommand(id, deck, next));
        }
    }
}
