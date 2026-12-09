using System.Collections.Generic;
using OpenSquare.Core.Assets;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// What the player picked for each deck of a structure before placing it
    /// (#823), in the placement tool's deck rows: kept per asset on this
    /// computer while the game runs, and sent with the place command
    /// (<c>PlaceAssetsCommand.Decks</c>).
    /// </summary>
    public static class DeckPicks
    {
        static readonly Dictionary<string, DeckChoice[]> s_Picks = new Dictionary<string, DeckChoice[]>();

        /// <summary>The pick for one deck of an asset; empty for its own.</summary>
        public static DeckChoice Of(string fullId, int deck) =>
            fullId != null && s_Picks.TryGetValue(fullId, out DeckChoice[] picks) && deck >= 0 && deck < picks.Length ? picks[deck] : default;

        public static void Set(string fullId, int deck, DeckChoice choice)
        {
            if (fullId == null || deck < 0 || deck >= StructureDeck.MaxDecks) return;
            if (!s_Picks.TryGetValue(fullId, out DeckChoice[] picks))
            {
                picks = new DeckChoice[StructureDeck.MaxDecks];
                s_Picks[fullId] = picks;
            }

            picks[deck] = choice;
        }

        /// <summary>The picks of an asset as the place command sends them, one text per deck; null when every deck carries its own.</summary>
        public static string[] Texts(CatalogAsset asset)
        {
            if (asset == null || asset.Definition.Decks.Count == 0 || !s_Picks.TryGetValue(asset.FullId, out DeckChoice[] picks)) return null;
            int count = System.Math.Min(asset.Definition.Decks.Count, StructureDeck.MaxDecks);
            var texts = new string[count];
            bool any = false;
            for (int d = 0; d < count; d++)
            {
                texts[d] = picks[d].Format();
                any |= texts[d].Length > 0;
            }

            return any ? texts : null;
        }
    }
}
