using System;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// Speeds the player sets on a railway (#1002): a restriction on a stretch
    /// of track, below the line speed its track and curves allow, as over a
    /// bridge, through a station or past a junction; and a top speed for a
    /// line's trains, below what they can do. Both go in steps of
    /// <see cref="StepKmh"/>, from <see cref="MinKmh"/>; 0 is none. Pure rules,
    /// km/h.
    /// </summary>
    public static class RailSpeedLimits
    {
        /// <summary>The steps restrictions and line top speeds are set in, km/h.</summary>
        public const int StepKmh = 10;

        /// <summary>The lowest restriction or line top speed, km/h.</summary>
        public const int MinKmh = 10;

        /// <summary>
        /// The highest restriction on a stretch of track, km/h: a track's own limit
        /// is a lane limit (<c>LaneRules.MaxSpeedLimit</c>), so faster track runs at
        /// its line speed or at most this.
        /// </summary>
        public const int MaxRestrictionKmh = 200;

        /// <summary>The highest line top speed, km/h (above any train's).</summary>
        public const int MaxTopSpeedKmh = 1200;

        /// <summary>
        /// The restriction a stretch whose line speed is <paramref name="lineKmh"/>
        /// gets when <paramref name="askedKmh"/> is asked for: down to a whole step,
        /// at least <see cref="MinKmh"/>, at most <see cref="MaxRestrictionKmh"/>;
        /// 0 (none) for 0 or less, and for anything not below the line speed, which
        /// a restriction never raises.
        /// </summary>
        public static int Restriction(float lineKmh, float askedKmh) => Below(lineKmh, askedKmh, MaxRestrictionKmh);

        /// <summary>
        /// A line's top speed when <paramref name="askedKmh"/> is asked for and its
        /// trains run at most <paramref name="trainKmh"/>: as <see cref="Restriction"/>,
        /// 0 (none) when not below the trains' own top speed.
        /// </summary>
        public static int TopSpeed(float trainKmh, float askedKmh) => Below(trainKmh, askedKmh, MaxTopSpeedKmh);

        static int Below(float ceilingKmh, float askedKmh, int most)
        {
            if (float.IsNaN(askedKmh) || askedKmh <= 0f || float.IsNaN(ceilingKmh) || ceilingKmh <= MinKmh) return 0;
            if (askedKmh >= ceilingKmh - 0.5f) return 0;
            int kmh = (int)Math.Floor(Math.Min(askedKmh, most) / StepKmh + 1e-4) * StepKmh;
            return Math.Max(MinKmh, kmh);
        }

        /// <summary>
        /// One step slower than <paramref name="currentKmh"/> (0: none, the full
        /// <paramref name="ceilingKmh"/>), as the inspector's and the lines panel's
        /// minus buttons set it; <paramref name="currentKmh"/> again when already
        /// at <see cref="MinKmh"/>.
        /// </summary>
        public static int Slower(float ceilingKmh, int currentKmh, int most = MaxRestrictionKmh)
        {
            if (ceilingKmh <= MinKmh) return 0;
            if (currentKmh <= 0)
            {
                // The step below the ceiling: 120 below 130, 110 below 120.
                int below = (int)Math.Ceiling(Math.Min(ceilingKmh, most + StepKmh) / StepKmh - 1e-4) * StepKmh - StepKmh;
                return Math.Max(MinKmh, Math.Min(below, most));
            }

            return Math.Max(MinKmh, currentKmh - StepKmh);
        }

        /// <summary>
        /// One step faster than <paramref name="currentKmh"/>; 0 (none) once that
        /// reaches the ceiling or goes beyond <paramref name="most"/>, and for none.
        /// </summary>
        public static int Faster(float ceilingKmh, int currentKmh, int most = MaxRestrictionKmh)
        {
            if (currentKmh <= 0) return 0;
            int up = currentKmh + StepKmh;
            return up >= ceilingKmh - 0.5f || up > most ? 0 : up;
        }
    }
}
