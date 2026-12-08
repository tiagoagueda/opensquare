using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Assets;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Assets
{
    /// <summary>
    /// The player's choice for one deck of a placed asset (#823,
    /// <see cref="DeckChoice"/>, as its text): kept on the placed asset's
    /// entity, saved with it (<see cref="PlacedAssetSaveSection"/>, version 2),
    /// kept when it is moved. A deck with none carries its asset's own.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct PlacedDeckChoice : IBufferElementData
    {
        /// <summary>The deck's index in <see cref="AssetDefinition.Decks"/>.</summary>
        public byte Deck;

        /// <summary><see cref="DeckChoice.Format"/>.</summary>
        public FixedString128Bytes Text;
    }

    /// <summary>Reads and changes the deck choices of placed assets (#823). Only commands change them.</summary>
    public static class PlacedDeckChoices
    {
        /// <summary>The entity of the placed asset with this id, or Entity.Null.</summary>
        public static Entity EntityOf(EntityManager em, int assetId)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<PlacedAsset>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<PlacedAsset> all = q.ToComponentDataArray<PlacedAsset>(Allocator.Temp);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].Id == assetId) return entities[i];
            }

            return Entity.Null;
        }

        /// <summary>The choice for one deck of a placed asset; empty when there is none.</summary>
        public static DeckChoice Of(EntityManager em, int assetId, int deck) => Of(em, EntityOf(em, assetId), deck);

        /// <summary>The choice for one deck of a placed asset's entity; empty when there is none.</summary>
        public static DeckChoice Of(EntityManager em, Entity placed, int deck)
        {
            if (placed == Entity.Null || !em.Exists(placed) || !em.HasBuffer<PlacedDeckChoice>(placed)) return default;
            DynamicBuffer<PlacedDeckChoice> buffer = em.GetBuffer<PlacedDeckChoice>(placed, isReadOnly: true);
            for (int i = 0; i < buffer.Length; i++)
            {
                if (buffer[i].Deck == deck && DeckChoice.TryParse(buffer[i].Text.ToString(), out DeckChoice c)) return c;
            }

            return default;
        }

        /// <summary>Every deck's choice text of a placed asset, by deck index ("" for none); empty when it has none.</summary>
        public static string[] Texts(EntityManager em, int assetId)
        {
            Entity placed = EntityOf(em, assetId);
            if (placed == Entity.Null || !em.HasBuffer<PlacedDeckChoice>(placed)) return System.Array.Empty<string>();
            DynamicBuffer<PlacedDeckChoice> buffer = em.GetBuffer<PlacedDeckChoice>(placed, isReadOnly: true);
            int count = 0;
            for (int i = 0; i < buffer.Length; i++) count = System.Math.Max(count, buffer[i].Deck + 1);
            var texts = new string[count];
            for (int i = 0; i < count; i++) texts[i] = string.Empty;
            for (int i = 0; i < buffer.Length; i++) texts[buffer[i].Deck] = buffer[i].Text.ToString();
            return texts;
        }

        /// <summary>
        /// Gives a placed asset the choices sent with it (one text per deck, by
        /// index): each kept only where its asset's deck allows all of it
        /// (<see cref="DeckChoices.Refusal"/>); the rest carry their own.
        /// </summary>
        public static void Set(EntityManager em, int assetId, AssetDefinition asset, IReadOnlyList<string> texts)
        {
            if (texts == null || asset == null) return;
            for (int d = 0; d < texts.Count && d < asset.Decks.Count && d < StructureDeck.MaxDecks; d++)
            {
                if (!DeckChoice.TryParse(texts[d], out DeckChoice choice) || choice.IsEmpty) continue;
                if (DeckChoices.Refusal(asset.Decks[d], choice) != null) continue;
                SetDeck(em, assetId, d, choice);
            }
        }

        /// <summary>Sets (or, with an empty choice, clears) one deck's choice of a placed asset. False when there is no such asset.</summary>
        public static bool SetDeck(EntityManager em, int assetId, int deck, DeckChoice choice)
        {
            Entity placed = EntityOf(em, assetId);
            if (placed == Entity.Null || deck < 0 || deck >= StructureDeck.MaxDecks) return false;
            DynamicBuffer<PlacedDeckChoice> buffer = em.HasBuffer<PlacedDeckChoice>(placed) ? em.GetBuffer<PlacedDeckChoice>(placed) : em.AddBuffer<PlacedDeckChoice>(placed);
            for (int i = buffer.Length - 1; i >= 0; i--)
            {
                if (buffer[i].Deck == deck) buffer.RemoveAt(i);
            }

            if (choice.IsEmpty) return true;

            // Kept in deck order, so every machine saves the same bytes.
            var entry = new PlacedDeckChoice { Deck = (byte)deck, Text = new FixedString128Bytes(choice.Format()) };
            int at = 0;
            while (at < buffer.Length && buffer[at].Deck < deck) at++;
            buffer.Insert(at, entry);
            return true;
        }

        /// <summary>
        /// A placed asset's deck as it is built: the asset's own, with the
        /// player's choice in place where it still allows it
        /// (<see cref="DeckChoices.Applied"/>).
        /// </summary>
        public static StructureDeck Applied(EntityManager em, int assetId, AssetDefinition asset, int deck)
        {
            StructureDeck own = asset.Decks[deck];
            if (!own.HasChoices) return own;
            return DeckChoices.Applied(own, Of(em, assetId, deck));
        }

        // ---------- Saving, inside the placed assets' section (version 2) ----------

        /// <summary>Writes a placed asset's choices: their count, then each deck's index and text.</summary>
        public static void Write(BinaryWriter o, EntityManager em, Entity placed)
        {
            if (!em.HasBuffer<PlacedDeckChoice>(placed))
            {
                o.Write((byte)0);
                return;
            }

            DynamicBuffer<PlacedDeckChoice> buffer = em.GetBuffer<PlacedDeckChoice>(placed, isReadOnly: true);
            int count = System.Math.Min(buffer.Length, StructureDeck.MaxDecks);
            o.Write((byte)count);
            for (int i = 0; i < count; i++)
            {
                o.Write(buffer[i].Deck);
                o.Write(buffer[i].Text.ToString());
            }
        }

        /// <summary>
        /// Reads what <see cref="Write"/> wrote onto the placed asset's entity.
        /// When the asset has changed since (another version of its package),
        /// each choice keeps what its deck still allows, and what is dropped is
        /// added to <paramref name="warnings"/>. A missing package keeps them all
        /// for when it is back.
        /// </summary>
        public static void Read(BinaryReader i, EntityManager em, Entity placed, AssetDefinition asset, string name, List<string> warnings)
        {
            int count = i.ReadByte();
            DynamicBuffer<PlacedDeckChoice> buffer = default;
            bool has = false;
            for (int k = 0; k < count; k++)
            {
                byte deck = i.ReadByte();
                string text = i.ReadString();
                if (!DeckChoice.TryParse(text, out DeckChoice choice) || choice.IsEmpty) continue;
                if (asset != null)
                {
                    var dropped = new List<string>();
                    choice = DeckChoices.Keep(deck < asset.Decks.Count ? asset.Decks[deck] : null, choice, dropped);
                    if (dropped.Count > 0)
                    {
                        string deckName = deck < asset.Decks.Count ? asset.Decks[deck].Name : deck.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        warnings?.Add($"placed asset '{name}', deck '{deckName}': its asset no longer offers {string.Join(", ", dropped)}; it carries the deck's own instead");
                    }

                    if (choice.IsEmpty) continue;
                }

                if (!has)
                {
                    buffer = em.HasBuffer<PlacedDeckChoice>(placed) ? em.GetBuffer<PlacedDeckChoice>(placed) : em.AddBuffer<PlacedDeckChoice>(placed);
                    has = true;
                }

                buffer.Add(new PlacedDeckChoice { Deck = deck, Text = new FixedString128Bytes(choice.Format()) });
            }
        }
    }
}
