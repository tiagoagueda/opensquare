using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>The parapets and railings of bridges (#1765): on which edges of which segments they stand.</summary>
    public sealed partial class RoadMeshPresenter
    {
        /// <summary>The segments with another deck beside theirs, by which side it is on: 1 left, 2 right; 4 over or under it, with trusses along both edges.</summary>
        readonly Dictionary<Entity, int> m_GuestSides = new Dictionary<Entity, int>();

        void CollectGuestDecks(EntityManager em)
        {
            m_GuestSides.Clear();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<SharedStructure>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                if (!RoadNetworkEditor.IsCarriedDeck(em, e, out SharedStructure share)) continue;
                m_GuestSides.TryGetValue(share.Host, out int host);
                if (share.Level != StructureLevel.Beside)
                {
                    (m_GuestSides[share.Host], m_GuestSides[e]) = (host | 4, 4);
                    continue;
                }

                m_GuestSides[share.Host] = host | (share.Offset < 0f ? 1 : 2);
                // The structure's own deck lies on the other side of the guest, which has a barrier of its own there (AddSharedDeck).
                m_GuestSides.TryGetValue(e, out int own);
                m_GuestSides[e] = own | (share.Offset < 0f ? 2 : 1);
            }
        }

        /// <summary>The edges of a segment where something else stands: 1 its left, 2 its right, 4 the trusses to another deck over or under it.</summary>
        int EdgesStamp(EntityManager em, Entity segment)
        {
            m_GuestSides.TryGetValue(segment, out int taken);
            if (em.HasComponent<RoadCrossSectionInfo>(segment))
            {
                NoiseWallSides walls = em.GetComponentData<RoadCrossSectionInfo>(segment).NoiseWalls;
                if ((walls & NoiseWallSides.Left) != 0) taken |= 1;
                if ((walls & NoiseWallSides.Right) != 0) taken |= 2;
            }

            return taken;
        }

        /// <summary>The parapets or railings along a segment's bridges, between its junctions.</summary>
        void AddEdges(EntityManager em, Entity segment, in RoadSegment s, CrossSection section, BridgePath path, IReadOnlyList<BridgeSpan> spans)
        {
            if (RoadMeshBuilder.IsTube(section) || RoadMeshBuilder.IsMaglevGuideway(section)) return;
            int taken = EdgesStamp(em, segment);
            m_Builder.AddDeckEdges(path, spans, section, path.AlongAt(math.saturate(s.StartT)), path.AlongAt(math.saturate(s.EndT)), (taken & 1) == 0, (taken & 2) == 0);
        }
    }
}
