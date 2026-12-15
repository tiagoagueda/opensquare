using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// The lane connections that lay one of OSM's crossovers inside an imported formation
    /// (issue #1116, <see cref="OsmStreetControl.Crossover"/>). The lane network runs each
    /// track of a line on into its own track beyond a node, so a double-track line has no
    /// way from one track to the other; at a crossover node each track is joined, as the
    /// lane connector would, to the track beside it beyond the node, both ways where the
    /// tracks run both ways. Free of Unity: the junction's links come in, its rules go out.
    /// </summary>
    public static class ImportCrossovers
    {
        /// <summary>Least sideways step from one track to another, metres: a smaller one is the same track.</summary>
        const float LeastStep = 0.5f;

        /// <summary>
        /// The connections to add at a crossover node: for each railway track coming in, the
        /// possible link to the nearest other track going out on an arm its own track runs on
        /// into (the game's link), not already one the junction has. In the order of the links,
        /// so every machine adds the same rules. Empty when there is none.
        /// </summary>
        public static List<LaneRule> Rules(IReadOnlyList<LaneLink> possible, IReadOnlyList<LaneLink> game)
        {
            var rules = new List<LaneRule>();
            if (possible == null || game == null) return rules;
            var picked = new Dictionary<(int segment, int lane, int toArm), int>();
            var order = new List<(int segment, int lane, int toArm)>();
            for (int i = 0; i < possible.Count; i++)
            {
                LaneLink link = possible[i];
                if (!IsTrack(link.Allowed) || link.FromArm == link.ToArm || Has(game, link)) continue;
                if (!RunsOn(game, link.FromArm, link.ToArm)) continue;
                float step = Math.Abs(link.ToLateral - link.FromLateral);
                if (step < LeastStep) continue;
                var key = (link.FromSegment, link.FromLane, link.ToArm);
                if (picked.TryGetValue(key, out int had))
                {
                    if (step < Math.Abs(possible[had].ToLateral - possible[had].FromLateral)) picked[key] = i;
                    continue;
                }

                picked[key] = i;
                order.Add(key);
            }

            foreach (var key in order)
            {
                LaneLink link = possible[picked[key]];
                rules.Add(LaneRule.Connect(link.FromSegment, link.FromLane, link.ToSegment, link.ToLane));
            }

            return rules;
        }

        /// <summary>A link for trains or trams only: railway track.</summary>
        static bool IsTrack(VehicleMask allowed) =>
            (allowed & (VehicleMask.Train | VehicleMask.Tram)) != 0 && (allowed & (VehicleMask.RoadVehicles | VehicleMask.Pedestrian)) == 0;

        static bool Has(IReadOnlyList<LaneLink> links, in LaneLink link)
        {
            foreach (LaneLink l in links)
            {
                if (l.Joins(link.FromSegment, link.FromLane, link.ToSegment, link.ToLane)) return true;
            }

            return false;
        }

        /// <summary>Whether the game runs railway track straight on from one arm into the other.</summary>
        static bool RunsOn(IReadOnlyList<LaneLink> game, int fromArm, int toArm)
        {
            foreach (LaneLink l in game)
            {
                if (l.FromArm == fromArm && l.ToArm == toArm && IsTrack(l.Allowed)) return true;
            }

            return false;
        }
    }
}
