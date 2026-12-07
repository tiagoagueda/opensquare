using System.Collections.Generic;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The run of road or track a segment is part of (issue #435;
    /// <see cref="NetworkRuns"/>): the segments built alike joined end to end
    /// through plain nodes, up to a junction, a dead end or a change of
    /// cross-section, in order. A change made from a segment's card can take
    /// the whole run, or a stretch of it dragged along.
    /// </summary>
    public static class SegmentRuns
    {
        /// <summary>The run through <paramref name="segment"/>, in order; empty when there is no such segment.</summary>
        public static List<Entity> RunOf(EntityManager em, Entity segment)
        {
            if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return new List<Entity>();
            CrossSection built = SegmentCrossSection.Read(em, segment);
            return NetworkRuns.Run<Entity, Entity>(segment,
                s =>
                {
                    RoadSegment d = em.GetComponentData<RoadSegment>(s);
                    return (d.Start, d.End);
                },
                node =>
                {
                    if (!em.Exists(node) || !em.HasBuffer<NodeSegment>(node)) return null;
                    DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
                    if (arms.Length != 2) return null;
                    return new List<Entity> { arms[0].Segment, arms[1].Segment };
                },
                s => em.Exists(s) && em.HasComponent<RoadSegment>(s) && !RoadNetworkEditor.IsLandmarkDeck(em, s) && Alike(SegmentCrossSection.Read(em, s), built));
        }

        /// <summary>Whether two stretches are built alike: the same strips, wires, lines under them, noise walls and preset.</summary>
        public static bool Alike(CrossSection a, CrossSection b) =>
            a != null && b != null && LaneDraft.Same(a, b) && a.NoiseWalls == b.NoiseWalls && a.Unlit == b.Unlit && a.Id == b.Id;
    }
}
