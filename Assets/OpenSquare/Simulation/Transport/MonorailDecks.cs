using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Assets;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The monorail decks of the landmarks placed (#592, after #591): stretches
    /// a structure carries a monorail's beams on by itself
    /// (<see cref="DeckNetwork.Monorail"/>). A monorail the player draws along
    /// one runs at the deck's height there (<see cref="Ground"/>, what its
    /// layout stands its piers on), and the view draws no piers or beams of the
    /// game's own on it: the landmark's model is the viaduct. Read from the
    /// placed assets each time, so a save needs nothing more.
    /// </summary>
    public static class MonorailDecks
    {
        /// <summary>How far across from a deck's line a monorail is taken to run on it, metres.</summary>
        public const double Reach = 4.0;

        /// <summary>How far above or below a deck's running surface a beam may be and still be on it, metres.</summary>
        public const float Level = 2f;

        /// <summary>Every placed landmark's monorail decks, their lines in the world.</summary>
        public static List<List<(double X, double Y, double Z)>> All(EntityManager em)
        {
            var decks = new List<List<(double X, double Y, double Z)>>();
            AssetCatalog catalog = AssetCatalog.Current;
            if (catalog == null)
            {
                return decks;
            }

            foreach (PlacedAsset placed in PlacedAssets.All(em))
            {
                AssetDefinition asset = catalog.Find(placed.AssetKey)?.Definition;
                if (asset?.Decks == null || asset.Decks.Count == 0)
                {
                    continue;
                }

                foreach (StructureDeck deck in asset.Decks)
                {
                    if (deck.Network != DeckNetwork.Monorail)
                    {
                        continue;
                    }

                    // Placed as the asset's other decks are (AssetCommands): its base on the ground, or at sea level.
                    float ground = MapSession.HasMap ? MapSession.GroundHeight(placed.Position.x, placed.Position.y) : 0f;
                    float sea = MapSession.HasMap ? MapSession.Current.Definition.SeaLevel : 0f;
                    decks.Add(deck.Place(placed.Position.x, placed.Position.y, placed.Yaw, StructureSpec.BaseHeight(asset, ground, sea), placed.MapFrame));
                }
            }

            return decks;
        }

        /// <summary>Whether a deck carries a monorail's running surface at (x, z), and at what height.</summary>
        public static bool Carries(List<List<(double X, double Y, double Z)>> decks, float x, float z, out float y)
        {
            y = 0f;
            bool found = false;
            foreach (List<(double X, double Y, double Z)> line in decks)
            {
                if (StructureDeck.Carries(line, x, z, Reach, out double at) && (!found || at > y))
                {
                    y = (float)at;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>
        /// Whether a monorail's running surface at this point lies on a deck: a
        /// deck carries it there, within <see cref="Level"/> of its height.
        /// </summary>
        public static bool OnDeck(List<List<(double X, double Y, double Z)>> decks, float x, float y, float z) =>
            decks.Count > 0 && Carries(decks, x, z, out float deck) && System.Math.Abs(deck - y) <= Level;

        /// <summary>
        /// The ground a monorail's layout stands its piers on: where a deck
        /// carries the line, the deck's running surface less the beam's usual
        /// height (so the beam runs at the deck's); elsewhere the ground or the
        /// water (<see cref="MonorailEditor.Ground"/>).
        /// </summary>
        public static float Ground(List<List<(double X, double Y, double Z)>> decks, MonorailType type, float x, float z) =>
            Carries(decks, x, z, out float deck) ? deck - type.BeamHeightM : MonorailEditor.Ground(x, z);
    }
}
