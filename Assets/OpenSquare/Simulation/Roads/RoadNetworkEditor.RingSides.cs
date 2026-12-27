using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    // The way round a roundabout, by the side traffic keeps to there (issue #1729): anticlockwise where it keeps right.
    public static partial class RoadNetworkEditor
    {
        /// <summary>The side traffic keeps to on a road built at a position now (#1729).</summary>
        public static TrafficSide RoadSideAt(float3 p) =>
            (MapSession.HasMap ? TerritoryLayer.SidesAt(MapSession.Current, p.xz) : SegmentSides.OfMap).Road;

        /// <summary>The sides a planned ring is built for: those of the ring it takes the place of, else of the area its centre lies in.</summary>
        static TrafficSides SidesOfRing(EntityManager em, RoundaboutPlan plan)
        {
            if (plan.Replaces != null)
            {
                foreach (Entity s in plan.Replaces.Segments) return SegmentSides.Of(em, s); // all of a ring has the same
            }

            TrafficSides sides = SegmentSides.OfMap;
            if (!MapSession.HasMap) return sides;
            TrafficSides there = TerritoryLayer.SidesAt(MapSession.Current, plan.Centre.xz);
            sides.Road = there.Road; // a road's own kinds, as for any road; the railways' stay the map's
            sides.Tram = there.Tram;
            return sides;
        }

        /// <summary>Notes the sides of a planned ring and lays its cross-section, laid out for the map's, out for them.</summary>
        static CrossSection LaidForItsPlace(EntityManager em, RoundaboutPlan plan, CrossSection ring)
        {
            plan.Sides = SidesOfRing(em, plan);
            return SegmentSides.Relaid(ring, SegmentSides.OfMap, plan.Sides);
        }

        static partial void TurnRings(EntityManager em, List<(Entity Segment, TrafficSides Sides)> rings, ref int changed) => changed += TurnRingsRound(em, rings);

        /// <summary>
        /// Turns whole roundabouts round (issue #1729): traffic goes the other way about the island on the same lanes, so the
        /// ring stays where it is, with what hangs on it, and only its lanes' direction and arrows change. For
        /// <see cref="SetSides(EntityManager, IReadOnlyList{Entity}, DrivingSide)"/>, which mirrors any other road: one segment
        /// of a ring is enough to turn all of it. Lane rules at its junctions that no longer fit are dropped. Returns how many
        /// segments changed; the junctions are shaped again.
        /// </summary>
        public static int TurnRingsRound(EntityManager em, IReadOnlyList<(Entity Segment, TrafficSides Sides)> rings)
        {
            var seen = new HashSet<Entity>();
            var touched = new HashSet<Entity>();
            var turned = new HashSet<Entity>();
            int changed = 0;
            foreach ((Entity first, TrafficSides sides) in rings)
            {
                if (seen.Contains(first) || !RoundaboutDesign.IsRing(SegmentCrossSection.Read(em, first))) continue;
                StandingRing ring = RingOf(em, first);
                seen.UnionWith(ring.Segments);
                var ordered = new List<Entity>(ring.Segments);
                ordered.Sort((a, b) => CompareOrder(em, a, b)); // the same on every machine (#1017)
                foreach (Entity s in ordered)
                {
                    TrafficSides was = SegmentSides.Of(em, s);
                    if (was.Equals(sides)) continue;
                    SegmentSides.Set(em, s, sides);
                    changed++;
                    if (was.Road == sides.Road) continue;
                    CrossSection old = SegmentCrossSection.Read(em, s), round = RoundaboutDesign.TurnedRound(old);
                    SegmentCrossSection.Write(em, s, round);
                    Transport.TransportEditor.RefitStreetStops(em, s, old, round);
                    turned.UnionWith(ring.Nodes);
                }

                touched.UnionWith(ring.Nodes);
            }

            if (changed == 0) return 0;
            Commit(em, touched);
            var nodes = new List<Entity>(turned);
            nodes.Sort((a, b) => CompareOrder(em, a, b));
            DropUnfitLaneRules(em, nodes);
            return changed;
        }
    }
}
