using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The road of a two-deck tunnel (#1679): each carriageway with its own lines, laid along the pieces its lanes
    /// follow (<see cref="DeckLayout.Lines"/>). The upper one carries its slab; the walls, the floor and the
    /// strips that stay outside (median, shoulders) are the tunnel's own drawing.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>Both carriageways of a segment, between its trims at the tunnel's mouths and up to the node where the tunnel goes on.</summary>
        public void AddTunnelDecks(in Bezier3 road, float startT, float endT, CrossSection section, DeckLayout decks)
        {
            float t0 = decks.OpensAtStart ? startT : 0f, t1 = decks.OpensAtEnd ? endT : 1f;
            bool wasOnDeck = m_OnDeck;
            m_OnDeck = true;
            try
            {
                foreach (bool upper in new[] { false, true })
                {
                    CrossSection deck = decks.Deck(section, upper, out float offset);
                    foreach (Bezier3 piece in decks.Lines(road, t0, t1, offset, upper))
                    {
                        float length = math.max(0.01f, piece.Length());
                        AddSegmentStrips(piece, length, deck);
                        AddDeckUnderside(piece, length, deck.HalfWidth, decks.Slab);
                    }
                }
            }
            finally
            {
                m_OnDeck = wasOnDeck;
            }
        }
    }
}
