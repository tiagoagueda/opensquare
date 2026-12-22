using System;
using OpenSquare.Core.Setup;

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

        /// <summary>The steps restrictions and line top speeds are set in where the region's units are imperial, mph (#1002).</summary>
        public const int StepMph = 5;

        /// <summary>
        /// How close to a step a speed counts as on it, in the units shown: a line's
        /// top speed is kept to a whole km/h, which reads within 0.31 mph of its step.
        /// </summary>
        const double OnStep = 0.35;

        /// <summary>A speed in km/h in the units shown (km/h or mph).</summary>
        public static double Shown(double kmh, UnitSystem units) =>
            units == UnitSystem.Imperial ? kmh / DisplayUnits.KilometresPerHourPerMph : kmh;

        /// <summary>A speed in the units shown back to km/h.</summary>
        public static float FromShown(double shown, UnitSystem units) =>
            (float)(units == UnitSystem.Imperial ? shown * DisplayUnits.KilometresPerHourPerMph : shown);

        /// <summary>The step in the units shown: 10 km/h, or 5 mph. The lowest speed is one step.</summary>
        public static int StepIn(UnitSystem units) => units == UnitSystem.Imperial ? StepMph : StepKmh;

        /// <summary>A speed in km/h as the whole number of the units a command carries it in (km/h or mph).</summary>
        public static int Whole(float kmh, UnitSystem units) => kmh <= 0f ? 0 : (int)Math.Round(Shown(kmh, units));

        /// <summary>
        /// The restriction, km/h, a stretch whose line speed is <paramref name="lineKmh"/>
        /// gets when <paramref name="askedKmh"/> is asked for: down to a whole step of
        /// the units (10 km/h, or 5 mph where they are imperial), at least one step,
        /// at most <see cref="MaxRestrictionKmh"/>; 0 (none) for 0 or less, and for
        /// anything not below the line speed, which a restriction never raises.
        /// </summary>
        public static float Restriction(float lineKmh, float askedKmh, UnitSystem units = UnitSystem.Metric) =>
            Below(lineKmh, askedKmh, MaxRestrictionKmh, units);

        /// <summary>
        /// A line's top speed, km/h, when <paramref name="askedKmh"/> is asked for and
        /// its trains run at most <paramref name="trainKmh"/>: as <see cref="Restriction"/>,
        /// 0 (none) when not below the trains' own top speed.
        /// </summary>
        public static float TopSpeed(float trainKmh, float askedKmh, UnitSystem units = UnitSystem.Metric) =>
            Below(trainKmh, askedKmh, MaxTopSpeedKmh, units);

        static float Below(float ceilingKmh, float askedKmh, int most, UnitSystem units)
        {
            int step = StepIn(units);
            if (float.IsNaN(askedKmh) || askedKmh <= 0f || float.IsNaN(ceilingKmh) || Shown(ceilingKmh, units) <= step) return 0f;
            if (askedKmh >= ceilingKmh - 0.5f) return 0f;
            double shown = Math.Floor(Math.Min(Shown(askedKmh, units), Shown(most, units)) / step + 1e-4) * step;
            return FromShown(Math.Max(step, shown), units);
        }

        /// <summary>
        /// One step slower than <paramref name="currentKmh"/> (0: none, the full
        /// <paramref name="ceilingKmh"/>), as the inspector's and the lines panel's
        /// minus buttons set it, km/h; <paramref name="currentKmh"/> again when
        /// already at the lowest step.
        /// </summary>
        public static float Slower(float ceilingKmh, float currentKmh, int most = MaxRestrictionKmh, UnitSystem units = UnitSystem.Metric)
        {
            int step = StepIn(units);
            double ceiling = Shown(ceilingKmh, units), cap = Shown(most, units);
            if (ceiling <= step) return 0f;
            double next;
            if (currentKmh <= 0f)
            {
                // The step below the ceiling: 120 below 130, 110 below 120; at most the cap's own step.
                next = Math.Ceiling(ceiling / step - 1e-4) * step - step;
                next = Math.Min(next, Math.Floor(cap / step + 1e-4) * step);
            }
            else
            {
                next = (Math.Ceiling((Shown(currentKmh, units) - OnStep) / step) - 1) * step;
            }

            return FromShown(Math.Max(step, next), units);
        }

        /// <summary>
        /// One step faster than <paramref name="currentKmh"/>, km/h; 0 (none) once that
        /// reaches the ceiling or goes beyond <paramref name="most"/>, and for none.
        /// </summary>
        public static float Faster(float ceilingKmh, float currentKmh, int most = MaxRestrictionKmh, UnitSystem units = UnitSystem.Metric)
        {
            if (currentKmh <= 0f) return 0f;
            int step = StepIn(units);
            float up = FromShown((Math.Floor((Shown(currentKmh, units) + OnStep) / step) + 1) * step, units);
            return up >= ceilingKmh - 0.5f || up > most + 0.5f ? 0f : up;
        }
    }
}
