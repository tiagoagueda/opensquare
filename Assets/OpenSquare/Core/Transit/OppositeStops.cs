using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>A stop beside a street, as <see cref="OppositeStops"/> compares them: where it stands, the way it faces (towards its street) and how wide that street is.</summary>
    public struct FacingStop
    {
        public long Key;
        public float X, Y, Z;

        /// <summary>Unit vector from the stop to its street.</summary>
        public float FacingX, FacingZ;

        /// <summary>Half its street's width, pavements included, metres.</summary>
        public float StreetHalfWidth;

        /// <summary>A bus stop drawn on a median (#1401): it faces the lane beside it, and the stop for the other way stands behind it on the same median.</summary>
        public bool Median;

        /// <summary>Half the median's width, metres (<see cref="Median"/>).</summary>
        public float MedianHalfWidth;

        /// <summary>Unit vector of the way vehicles run past a stop on a median; zero when they run both ways or it is not known.</summary>
        public float RunsX, RunsZ;
    }

    /// <summary>
    /// The stop across the street (#1321): where a line out and back calls on its way back.
    /// Two stops are a pair when they stand at about one height on either side of one street (or of
    /// the two roadways of a divided one) and face each other, no further apart along it than the
    /// rules allow (<see cref="TransitRules.WayBackStopMetres"/>). Whether the line's vehicles run the
    /// other way past it, and get there, is for the lanes to say (the transport service). Two bus stops on one median, a
    /// side each, are a pair too, though they stand back to back (#1579). Free of Unity.
    /// </summary>
    public static class OppositeStops
    {
        /// <summary>The widest strip between the two roadways of a divided street that is still one street to cross, metres.</summary>
        public const float WidestMedianMetres = 15f;

        /// <summary>How far behind the edge of its street a kerb stop stands, metres, at most.</summary>
        public const float KerbSetbackMetres = 2f;

        /// <summary>How much higher or lower the other stop may be: one storey would be another street, above or below.</summary>
        public const float LevelMetres = 4f;

        /// <summary>How nearly they must face each other: the cosine of 45 degrees off it, for a street that bends between them.</summary>
        const float FacesBack = -0.7f;

        /// <summary>How far apart the middles of two stops on one median may lie beyond their half widths, metres: the street is seldom drawn quite straight.</summary>
        const float MedianSlackMetres = 1f;

        /// <summary>
        /// Whether <paramref name="other"/> is across the street from <paramref name="stop"/>, at most
        /// <paramref name="alongMax"/> metres further along it either way; <paramref name="along"/> is how far.
        /// </summary>
        public static bool AreOpposite(in FacingStop stop, in FacingStop other, float alongMax, out float along)
        {
            along = 0f;
            if (other.Key == stop.Key) return false;
            float dx = other.X - stop.X, dz = other.Z - stop.Z;
            float across = dx * stop.FacingX + dz * stop.FacingZ;
            along = Math.Abs(dx * stop.FacingZ - dz * stop.FacingX);
            if (along > alongMax || Math.Abs(other.Y - stop.Y) > LevelMetres) return false;
            if (stop.Median && other.Median) return OnOneMedian(stop, other, Math.Abs(across));
            if (across <= 0f) return false;
            if (stop.FacingX * other.FacingX + stop.FacingZ * other.FacingZ > FacesBack) return false;
            return across <= stop.StreetHalfWidth + other.StreetHalfWidth + 2f * KerbSetbackMetres + WidestMedianMetres;
        }

        /// <summary>Two stops back to back on one median, for buses running opposite ways (#1579).</summary>
        static bool OnOneMedian(in FacingStop stop, in FacingStop other, float across) =>
            across <= stop.MedianHalfWidth + other.MedianHalfWidth + MedianSlackMetres &&
            stop.FacingX * other.FacingX + stop.FacingZ * other.FacingZ <= FacesBack &&
            (stop.RunsX == 0f && stop.RunsZ == 0f || other.RunsX == 0f && other.RunsZ == 0f || stop.RunsX * other.RunsX + stop.RunsZ * other.RunsZ <= FacesBack);

        /// <summary>
        /// For each of a line's <paramref name="stops"/>, the place in <paramref name="others"/> of the stop across the
        /// street from it, -1 for none. The nearest along the street of each pair; one stop serves as the other side of
        /// one stop only, the nearest. Stops the line calls at already are nobody's other side: the player has said
        /// how both sides are served. The same on every machine: ties go to the lower key.
        /// </summary>
        public static int[] Pair(IReadOnlyList<FacingStop> stops, IReadOnlyList<FacingStop> others, float alongMax)
        {
            var own = new HashSet<long>();
            foreach (FacingStop s in stops) own.Add(s.Key);
            var pairs = new List<(float along, long key, int stop, int other)>();
            for (int i = 0; i < stops.Count; i++)
            {
                for (int k = 0; k < others.Count; k++)
                {
                    if (own.Contains(others[k].Key)) continue;
                    if (AreOpposite(stops[i], others[k], alongMax, out float along)) pairs.Add((along, others[k].Key, i, k));
                }
            }

            pairs.Sort((a, b) => a.along != b.along ? a.along.CompareTo(b.along) : a.key != b.key ? a.key.CompareTo(b.key) : a.stop.CompareTo(b.stop));
            var found = new int[stops.Count];
            for (int i = 0; i < found.Length; i++) found[i] = -1;
            var taken = new Dictionary<long, long>(); // the other side, and the stop it is the other side of (a line may call at one stop twice)
            foreach ((float _, long key, int stop, int other) in pairs)
            {
                if (found[stop] >= 0 || (taken.TryGetValue(key, out long of) && of != stops[stop].Key)) continue;
                found[stop] = other;
                taken[key] = stops[stop].Key;
            }

            return found;
        }
    }
}
