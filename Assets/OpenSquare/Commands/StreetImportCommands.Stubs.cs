using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Stubs a refused street leaves (issue #1112): where one piece of a street is refused (a pier in its way,
    /// too steep), the street's other pieces end in the open a few metres from a junction. A short stub left
    /// ending where the refused piece would have gone on is dropped with it, back to the junction it leaves
    /// from, so nothing is built that leads nowhere. Part of <see cref="ImportStreetsCommand"/>.
    /// </summary>
    public sealed partial class ImportStreetsCommand
    {
        /// <summary>Longest stub dropped with a refused street, metres: longer streets are worth keeping as dead ends.</summary>
        public const float StubLength = 40f;

        /// <summary>Street segments dropped because they were left as short stubs by a refused piece (issue #1112).</summary>
        public int StubsDropped { get; private set; }

        /// <summary>The ends of the street pieces this batch refused, in order (issue #1112).</summary>
        [Net.NotSent] List<NVector2> m_RefusedEnds = new List<NVector2>();

        /// <summary>Notes a refused street piece's ends, whose stubs <see cref="DropStubs"/> then drops.</summary>
        void NoteRefused(OsmStreetPiece piece)
        {
            if (piece.Profile == null || piece.Profile.Rail != null) return;   // railways' ends are the rail import's
            m_RefusedEnds ??= new List<NVector2>();

            // Only its ends inside its street between two junctions: OSM has no other street there, and the
            // street's other pieces are in this batch (NextBatch never splits a street). At a junction, a street
            // of a later batch may still come to the end left open.
            if (piece.StartAlong > 0.01f) m_RefusedEnds.Add(piece.A);
            if (piece.EndAlong < piece.EdgeLength - 0.01f) m_RefusedEnds.Add(piece.D);
        }

        /// <summary>
        /// Drops the stubs left at refused pieces' ends: from a dead end there, back along the street through
        /// its nodes of two arms to the first junction (or another dead end), when that is no longer than
        /// <see cref="StubLength"/>. Ends in the order the pieces came, so the result depends only on the data.
        /// </summary>
        void DropStubs(EntityManager em)
        {
            if (m_RefusedEnds == null || m_RefusedEnds.Count == 0) return;
            var chain = new List<Entity>();
            foreach (NVector2 end in m_RefusedEnds)
            {
                Entity node = RoadNetworkEditor.FindNode(em, At(end), JoinRadius);
                if (node == Entity.Null || !Stub(em, node, chain)) continue;
                foreach (Entity segment in chain)
                {
                    if ((Simulation.Stations.PlatformGuard.RemovalRefusal(em, segment) ?? Simulation.Freight.FreightGuard.RemovalRefusal(em, segment)) != null) continue;   // #1388, #1363: a platform or a loading place keeps it
                    if (RoadNetworkEditor.Bulldoze(em, segment)) StubsDropped++;
                }
            }

            m_RefusedEnds.Clear();
        }

        /// <summary>Whether a dead end at <paramref name="node"/> is a stub of at most <see cref="StubLength"/>; its segments into <paramref name="chain"/>.</summary>
        static bool Stub(EntityManager em, Entity node, List<Entity> chain)
        {
            chain.Clear();
            if (Arms(em, node) != 1) return false;
            float length = 0f;
            Entity at = node, from = Entity.Null;
            while (true)
            {
                Entity segment = Entity.Null;
                foreach (NodeSegment s in em.GetBuffer<NodeSegment>(at, isReadOnly: true))
                {
                    if (s.Segment != from && em.Exists(s.Segment)) segment = s.Segment;
                }

                if (segment == Entity.Null || chain.Contains(segment)) return false;
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                if (RailSections.RailOf(SegmentCrossSection.Read(em, segment)) != null) return false;   // track is the rail import's
                length += data.Length;
                if (length > StubLength) return false;
                chain.Add(segment);
                at = data.Start == at ? data.End : data.Start;
                from = segment;
                int arms = Arms(em, at);
                if (arms != 2) return true;   // a junction, or the other end of a piece standing alone
            }
        }

        static int Arms(EntityManager em, Entity node) => em.HasBuffer<NodeSegment>(node) ? em.GetBuffer<NodeSegment>(node, isReadOnly: true).Length : 0;
    }
}
