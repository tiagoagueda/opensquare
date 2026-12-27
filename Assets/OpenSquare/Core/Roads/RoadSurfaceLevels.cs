using System;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// How far a road's surfaces lie over its line, metres (#1746): over the ground under a road that follows it, over
    /// the road's own heights on a deck or in a tunnel. One rule for the road mesh, which lays its strips at these
    /// heights, and for the traffic drawn on them, so wheels and feet stand on the surface and not in it. Trams and
    /// trains alone stay at the line: their wires, platforms and conductor rails are all measured from it
    /// (<see cref="RunsAtTheLine"/>). Plain maths, tested without Unity.
    /// </summary>
    public static class RoadSurfaceLevels
    {
        /// <summary>The carriageway, and every other low strip (cycle tracks, parking, shoulders), over the road's line.</summary>
        public const float Carriageway = 0.25f;

        /// <summary>Pavements, verges, medians and buffers over the road's line: a kerb above the carriageway.</summary>
        public const float Pavement = 0.4f;

        /// <summary>How far a pavement stands above the carriageway beside it.</summary>
        public const float Kerb = Pavement - Carriageway;

        /// <summary>A dropped kerb's ramp reaches this far out from the kerb into the road, where a crossing meets it.</summary>
        public const float KerbRampMetres = 0.7f;

        /// <summary>
        /// Whether a strip stands on a kerb above the carriageway: pavements, planting, medians and buffers, but not on
        /// ballast nor inside a tram corridor, which lie as low as its track.
        /// </summary>
        public static bool IsRaised(LaneType type, Surface surface, bool inTramCorridor) =>
            (type == LaneType.Sidewalk || type == LaneType.Planting || type == LaneType.Median || type == LaneType.Buffer)
            && surface != Surface.Ballast && !inTramCorridor;

        /// <summary>A strip's surface over the road's line: the pavement's for a raised one, the carriageway's for any other.</summary>
        public static float Of(bool raised) => raised ? Pavement : Carriageway;

        /// <summary>
        /// How far over its road's line the strip a lane of this type runs on lies: the pavement's height for a
        /// pavement, the carriageway's for anything driven on, track in the street included (a bus on it stands on the paving).
        /// </summary>
        public static float OfLane(LaneType type, Surface surface) => Of(IsRaised(type, surface, false));

        /// <summary>
        /// Whether what travels this way is drawn at its lane's line and not on the paving over it: trams and trains,
        /// whose wires, platforms and conductor rails are measured from the track's line.
        /// </summary>
        public static bool RunsAtTheLine(Traffic.TravelMode mode) => mode == Traffic.TravelMode.Tram || mode == Traffic.TravelMode.Train;

        /// <summary>
        /// Where the kerb is on a crossing, metres from the end on a pavement <paramref name="pavementWidth"/> wide: at
        /// the pavement's edge, half its width from its middle, never more than three tenths of the crossing.
        /// </summary>
        public static float CrossingKerb(float pavementWidth, float crossingLength) => Math.Min(pavementWidth * 0.5f, crossingLength * 0.3f);

        /// <summary>
        /// How far over the road's line someone on a crossing walks, <paramref name="along"/> metres from its first end:
        /// at each end's own level as far as the kerb, down the dropped kerb's ramp, on the carriageway between the two.
        /// An end that is no higher than the carriageway (a shoulder) has no kerb to come down.
        /// </summary>
        /// <param name="length">From the middle of one pavement to the middle of the other, metres.</param>
        /// <param name="fromLevel">The first end's level over the road's line, and <paramref name="fromWidth"/> its pavement's width.</param>
        /// <param name="toLevel">The second end's level, and <paramref name="toWidth"/> its pavement's width.</param>
        public static float OnCrossing(float along, float length, float fromLevel, float fromWidth, float toLevel, float toWidth)
        {
            if (!(length > 0f)) return Math.Max(fromLevel, toLevel);
            float fromKerb = CrossingKerb(fromWidth, length), toKerb = length - CrossingKerb(toWidth, length);
            if (along <= fromKerb) return fromLevel;
            if (along >= toKerb) return toLevel;
            // Each ramp has half the road at most, so two meet in the middle of a narrow one.
            float ramp = Math.Min(KerbRampMetres, (toKerb - fromKerb) * 0.5f);
            bool first = along - fromKerb <= toKerb - along;
            float level = first ? fromLevel : toLevel, past = first ? along - fromKerb : toKerb - along;
            if (past >= ramp || ramp <= 0f) return Carriageway;
            return level + (Carriageway - level) * (past / ramp);
        }

        /// <summary>The level a share of the way from one lane's to the next's, round a corner or through a turn.</summary>
        public static float Between(float fromLevel, float toLevel, float share) =>
            fromLevel + (toLevel - fromLevel) * Math.Max(0f, Math.Min(1f, share));
    }
}
