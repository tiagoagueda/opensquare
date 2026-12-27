using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>Two-deck tunnels (#1679) as the lanes were built with them, by segment, for the drawn road to follow.</summary>
    public sealed partial class RoadMeshPresenter
    {
        readonly Dictionary<Entity, DeckLayout> m_Decks = new Dictionary<Entity, DeckLayout>();

        /// <summary>Nodes inside a two-deck tunnel, where its decks go on from one segment to the next.</summary>
        readonly HashSet<Entity> m_DeckNodes = new HashSet<Entity>();

        void CollectDecks(EntityManager em)
        {
            m_Decks.Clear();
            m_DeckNodes.Clear();
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            DeckLayout[] decks = lanes?.Network?.Decks;
            if (decks == null || lanes.Segments == null) return;
            for (int i = 0; i < decks.Length && i < lanes.Segments.Length; i++)
            {
                Entity segment = lanes.Segments[i];
                if (decks[i] == null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) continue;
                m_Decks[segment] = decks[i];
                RoadSegment s = em.GetComponentData<RoadSegment>(segment);
                if (!decks[i].OpensAtStart) m_DeckNodes.Add(s.Start);
                if (!decks[i].OpensAtEnd) m_DeckNodes.Add(s.End);
            }
        }

        bool DecksGoOn(Entity node) => m_DeckNodes.Contains(node);
    }
}
