using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Transit
{
    /// <summary>What a source tells about where a real stop is (#1288), on the map (X east, Y north), for the import to put it beside a street.</summary>
    public struct RealStopPlace
    {
        /// <summary>The stop: where passengers wait, or (an OSM <c>stop_position</c>) where the vehicle stops, on the street's centre line.</summary>
        public Vector2 Position;

        /// <summary>Where passengers wait, when the source gives it apart from <see cref="Position"/>.</summary>
        public bool HasPlatform;
        public Vector2 Platform;

        /// <summary>The way the line runs past it, a unit vector; zero when unknown.</summary>
        public Vector2 Travel;
    }

    /// <summary>
    /// Which side of its street a real stop stands on (#1288). An OSM
    /// <c>stop_position</c> is a point of the street's centre line and has no side
    /// of its own: the side is its platform's, else the kerb on the traffic side
    /// for the way the line runs. Free of Unity.
    /// </summary>
    public static class RealStopSides
    {
        /// <summary>A stop nearer to the centre line than this has no side of its own, metres: an imported street's curve is this close to the surveyed one.</summary>
        public const float OnCentreLine = 1f;

        /// <summary>The farthest a platform is from where its vehicles stop, metres.</summary>
        public const float PlatformReach = 40f;

        /// <summary>Metres from a street's line to a point, positive to the right of <paramref name="along"/> (a unit vector).</summary>
        public static float Across(Vector2 on, Vector2 along, Vector2 point) => Vector2.Dot(point - on, new Vector2(along.Y, -along.X));

        /// <summary>
        /// The side of a street a stop is on: +1 to the right of <paramref name="along"/> (the street's direction at
        /// <paramref name="on"/>, its nearest point), -1 to the left. Its platform's side; else its own, when it is off
        /// the centre line; else the kerb the line's vehicles run beside: the right one in right-hand traffic, the left
        /// one in left-hand. <paramref name="oneWay"/> is the way the line's vehicles may run along the street: +1 or -1
        /// when only one way, 0 for both (then the way the line runs).
        /// </summary>
        public static int Side(Vector2 on, Vector2 along, in RealStopPlace stop, bool rightHand, int oneWay = 0)
        {
            if (stop.HasPlatform)
            {
                float platform = Across(on, along, stop.Platform);
                if (Math.Abs(platform) > OnCentreLine) return platform > 0f ? 1 : -1;
            }

            float own = Across(on, along, stop.Position);
            if (Math.Abs(own) > OnCentreLine) return own > 0f ? 1 : -1;
            int way = oneWay != 0 ? oneWay : Vector2.Dot(stop.Travel, along) >= 0f ? 1 : -1;
            return rightHand ? way : -way;
        }

        /// <summary>Whether the source says how far from the street's line the stop stands: its platform or the stop itself is off the centre line.</summary>
        public static bool KnowsHowFar(Vector2 on, Vector2 along, in RealStopPlace stop, out float metres)
        {
            metres = stop.HasPlatform ? Math.Abs(Across(on, along, stop.Platform)) : 0f;
            if (metres <= OnCentreLine) metres = Math.Abs(Across(on, along, stop.Position));
            return metres > OnCentreLine;
        }

        /// <summary>
        /// The way a line runs past its stop <paramref name="index"/>: between the directions from the stop before and to the
        /// stop after (a loop's last stop is before its first); a unit vector, or zero when every stop is in one place.
        /// </summary>
        public static Vector2 TravelAt(IReadOnlyList<RealStop> stops, int index, bool loop)
        {
            Vector2 from = Vector2.Zero, to = Vector2.Zero;
            int n = stops.Count;
            if (index > 0 || (loop && n > 2)) from = Unit(stops[index].Position - stops[(index + n - 1) % n].Position);
            if (index < n - 1 || (loop && n > 2)) to = Unit(stops[(index + 1) % n].Position - stops[index].Position);
            Vector2 way = Unit(from + to);
            return way != Vector2.Zero ? way : to != Vector2.Zero ? to : from;
        }

        static Vector2 Unit(Vector2 v)
        {
            float length = v.Length();
            return length > 1e-3f ? v / length : Vector2.Zero;
        }
    }
}
