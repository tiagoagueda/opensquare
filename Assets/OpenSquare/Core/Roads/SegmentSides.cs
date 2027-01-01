using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using Unity.Entities;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// The sides traffic keeps to on a road or track segment whose sides are not the map's (issue #1729). A segment without
    /// it has the map's. Its cross-section is laid out for them already. Fixed when it is built, from the area it is built
    /// in; the driving-side brush changes it. Split pieces keep the original's. Everything about one segment reads
    /// <see cref="Of"/>, never the map's sides.
    /// </summary>
    public struct SegmentSides : IComponentData
    {
        public TrafficSides Sides;

        /// <summary>The sides the map has: those of every segment without its own.</summary>
        public static TrafficSides OfMap => GameSetup.Current?.TrafficSides ?? TrafficSides.Default;

        /// <summary>The sides traffic keeps to on a segment.</summary>
        public static TrafficSides Of(EntityManager em, Entity segment) =>
            em.HasComponent<SegmentSides>(segment) ? em.GetComponentData<SegmentSides>(segment).Sides : OfMap;

        /// <summary>Notes a segment's sides, and only that: its cross-section is the caller's to lay out (<see cref="Relaid"/>).</summary>
        public static void Set(EntityManager em, Entity segment, TrafficSides sides)
        {
            bool has = em.HasComponent<SegmentSides>(segment);
            if (sides.Equals(OfMap))
            {
                if (has) em.RemoveComponent<SegmentSides>(segment);
            }
            else if (has) em.SetComponentData(segment, new SegmentSides { Sides = sides });
            else em.AddComponentData(segment, new SegmentSides { Sides = sides });
        }

        /// <summary>
        /// The side a cross-section is laid out for: a railway's its kind's, everything else's the road's. Tram tracks in a
        /// street are laid out with the road, and the lane network turns them to the trams' side (<see cref="LaneNetworkBuilder"/>).
        /// </summary>
        public static TrafficSide LaidFor(CrossSection section, TrafficSides sides) => SideRuns.LaidFor(section, sides);

        /// <summary>A cross-section laid out for some sides, laid out for others: mirrored where its side changes, else the same one (<see cref="SideRuns.Relaid"/>).</summary>
        public static CrossSection Relaid(CrossSection section, TrafficSides from, TrafficSides to) => SideRuns.Relaid(section, from, to);

        /// <summary>Whether a segment's strips lie the other way round than those of the same cross-section laid out for the map.</summary>
        public static bool LaidOtherWay(EntityManager em, Entity segment)
        {
            if (!em.HasComponent<SegmentSides>(segment)) return false;
            CrossSection section = SegmentCrossSection.Read(em, segment);
            return LaidFor(section, Of(em, segment)) != LaidFor(section, OfMap);
        }
    }
}
