using System;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Which road's surface lies on top where two pieces still overlap at a
    /// node (#1203): pieces are trimmed so they do not (<see cref="JunctionPlate"/>,
    /// <see cref="RoadForks"/>), but a short piece cannot be cut back past
    /// <see cref="Lanes.IntersectionGeometry.MaxTrimShare"/> of its length, and
    /// two surfaces at one height flicker against each other. So each road's
    /// mesh is raised a little by its rank, the main road above a ramp or a side
    /// street, each step higher than a road's markings stand above its
    /// asphalt, so the lower road's lane lines do not show through the upper.
    /// A junction's surface lies at the rank of the highest road that meets
    /// there, over any end of a lesser one. Plain maths, tested without Unity.
    /// </summary>
    public static class RoadSurfaceOrder
    {
        /// <summary>How far a road's markings stand above its asphalt, metres.</summary>
        public const float MarkingLift = 0.01f;

        /// <summary>Each rank lies this far above the one below, metres: more than <see cref="MarkingLift"/>.</summary>
        public const float Step = 0.011f;

        /// <summary>The highest rank.</summary>
        public const int MaxRank = 5;

        /// <summary>
        /// A road's rank: by its class (streets 0, collectors 1, avenues and rural
        /// roads 2, trunk roads and motorways 3), one more for three driving lanes
        /// or more, two for five or more. Deterministic, so a junction's pieces
        /// always lie in the same order.
        /// </summary>
        public static int Rank(RoadClass roadClass, int drivingLanes) => Rank(roadClass, drivingLanes, false);

        /// <summary>
        /// A road's rank, as <see cref="Rank(RoadClass, int)"/>; a slip road (<paramref name="link"/>,
        /// <see cref="Lanes.CrossSection.Link"/>, issue #1244) lies one below its class whatever its lanes,
        /// so always below its carriageway (which is never below its class), where they overlap at a gore.
        /// </summary>
        public static int Rank(RoadClass roadClass, int drivingLanes, bool link)
        {
            int tier;
            switch (roadClass)
            {
                case RoadClass.Collector: tier = 1; break;
                case RoadClass.Arterial:
                case RoadClass.Rural: tier = 2; break;
                case RoadClass.Trunk:
                case RoadClass.Motorway: tier = 3; break;
                default: tier = 0; break;
            }

            if (link) return Math.Max(0, tier - 1);
            int lanes = drivingLanes >= 5 ? 2 : drivingLanes >= 3 ? 1 : 0;
            return Math.Min(MaxRank, tier + lanes);
        }

        /// <summary>
        /// What a road's carriageway is mostly laid in: the surface covering the
        /// most width of its traffic lanes (not track). Asphalt when it has none.
        /// </summary>
        public static Surface CarriagewaySurface(CrossSection section)
        {
            Surface best = Surface.Asphalt;
            float bestWidth = 0f;
            for (int k = 0; k < section.Lanes.Count; k++)
            {
                LaneSpec lane = section.Lanes[k];
                if (!lane.Type.IsForMovingVehicles() || lane.Type.IsTrack())
                {
                    continue;
                }

                float width = 0f;
                for (int m = 0; m < section.Lanes.Count; m++)
                {
                    if (section.Lanes[m].Surface == lane.Surface && section.Lanes[m].Type.IsForMovingVehicles() && !section.Lanes[m].Type.IsTrack())
                    {
                        Unity.Mathematics.float2 edge = section.LaneEdges(m);
                        width += edge.y - edge.x;
                    }
                }

                if (width > bestWidth)
                {
                    best = lane.Surface;
                    bestWidth = width;
                }
            }

            return best;
        }

        /// <summary>How far a road of this rank is raised, metres.</summary>
        public static float Bias(int rank) => Math.Max(0, Math.Min(MaxRank, rank)) * Step;
    }
}
