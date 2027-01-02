using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Tutorials
{
    /// <summary>
    /// Which pieces of road <see cref="TutorialStats.StreetsWithoutPower"/>
    /// and <see cref="TutorialStats.StreetsWithoutWater"/> count (#1998):
    /// every street buildings can stand on, bought, built free or imported,
    /// but not the main road a generated map starts with, which needs no lines
    /// of its own. Unity-free; <c>TutorialCityStats</c> reads the city.
    /// </summary>
    public static class TutorialStreets
    {
        /// <summary>A walking street is at least this wide, metres; narrower is a path.</summary>
        public const float WalkingStreetWidth = 6f;

        /// <summary>How far off the planned line a piece of the map's road may lie, metres.</summary>
        public const float Tolerance = 3f;

        /// <summary>True for a street with buildings along it: no motorway or trunk road, no path and no track.</summary>
        public static bool IsStreet(RoadClass roadClass, bool carLane, float width)
        {
            switch (roadClass)
            {
                case RoadClass.Motorway:
                case RoadClass.Trunk:
                    return false;
                case RoadClass.Footway:
                    return width >= WalkingStreetWidth;
                default:
                    return carLane;
            }
        }

        /// <summary>As <see cref="IsStreet(RoadClass, bool, float)"/>, for what the player draws with; null is the road tool's own street.</summary>
        public static bool IsStreet(CrossSection section) =>
            section == null || (section.Network == TrackNetwork.Road && IsStreet(section.Class, section.Lanes.Exists(l => l.Type == LaneType.Driving), section.TotalWidth));

        /// <summary>True when every one of <paramref name="points"/> lies on <paramref name="line"/> (within <see cref="Tolerance"/>).</summary>
        public static bool RunsAlong(IReadOnlyList<TutorialPoint> line, IReadOnlyList<TutorialPoint> points)
        {
            if (line == null || line.Count < 2 || points == null || points.Count == 0)
            {
                return false;
            }

            foreach (TutorialPoint p in points)
            {
                bool on = false;
                for (int i = 1; i < line.Count && !on; i++)
                {
                    on = TutorialPlaces.NearestOnSegment(line[i - 1], line[i], p).DistanceSquaredTo(p) <= Tolerance * Tolerance;
                }

                if (!on)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Whether a street with no line counts: one that was paid for always
        /// does; a free one unless it is the map's own road. Null when that is
        /// not known (<paramref name="mapRoad"/> is null).
        /// </summary>
        public static bool? Counts(long paidCents, IReadOnlyList<TutorialPoint> mapRoad, IReadOnlyList<TutorialPoint> points)
        {
            if (paidCents > 0)
            {
                return true;
            }

            return mapRoad == null ? (bool?)null : !RunsAlong(mapRoad, points);
        }
    }
}
