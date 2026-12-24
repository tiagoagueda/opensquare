using System;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// RECAT-EU's six wake groups (issue #1419), from the heaviest: A super (the
    /// A380), B upper heavy, C lower heavy, D upper medium, E lower medium, F
    /// light. Worked out from the ICAO category and the span
    /// (<see cref="WakeSeparation.GroupOf(WakeCategory, double)"/>), never saved.
    /// </summary>
    public enum WakeGroup : byte
    {
        A,
        B,
        C,
        D,
        E,
        F,
    }

    /// <summary>
    /// How far a plane keeps behind the one before it on a runway, by their wake
    /// (issue #1419; docs/AVIATION.md "Several runways"): on the final approach a
    /// distance by the leader's and the follower's wake, flown at the follower's
    /// approach speed, and between departures a time. RECAT-EU's six groups
    /// (EUROCONTROL RECAT-EU, [S]) or ICAO Doc 4444's four categories, by
    /// <see cref="RunwayRules.Recat"/>. A pair the table leaves at the radar
    /// minimum keeps the runway's own gap (<see cref="FlightPlans.ArrivalSpacingS"/>,
    /// <see cref="FlightPlans.DepartureSpacingS"/>). Plain arithmetic.
    /// </summary>
    public static class WakeSeparation
    {
        /// <summary>RECAT-EU arrival distances, nautical miles, leader by row (A to F), follower by column; 0: the radar minimum.</summary>
        static readonly double[,] RecatArrivalNm =
        {
            { 3, 4, 5, 5, 6, 8 },
            { 0, 3, 4, 4, 5, 7 },
            { 0, 0, 3, 3, 4, 6 },
            { 0, 0, 0, 0, 0, 5 },
            { 0, 0, 0, 0, 0, 4 },
            { 0, 0, 0, 0, 0, 3 },
        };

        /// <summary>RECAT-EU departure times, seconds, leader by row, follower by column; 0: the runway's own gap.</summary>
        static readonly double[,] RecatDepartureS =
        {
            { 0, 100, 120, 140, 160, 180 },
            { 0, 0, 0, 100, 120, 140 },
            { 0, 0, 0, 80, 100, 120 },
            { 0, 0, 0, 0, 0, 120 },
            { 0, 0, 0, 0, 0, 100 },
            { 0, 0, 0, 0, 0, 0 },
        };

        /// <summary>ICAO Doc 4444 arrival distances, nautical miles, by category (light, medium, heavy, super): leader by row, follower by column.</summary>
        static readonly double[,] IcaoArrivalNm =
        {
            { 0, 0, 0, 0 },
            { 5, 0, 0, 0 },
            { 6, 5, 4, 0 },
            { 8, 7, 6, 0 },
        };

        /// <summary>ICAO Doc 4444 departure times, seconds, by category: leader by row, follower by column.</summary>
        static readonly double[,] IcaoDepartureS =
        {
            { 0, 0, 0, 0 },
            { 120, 0, 0, 0 },
            { 120, 120, 0, 0 },
            { 180, 180, 120, 0 },
        };

        /// <summary>A plane's RECAT-EU group: super is A; heavy B from a 60 m span, else C; medium D from a 32 m span, else E; light F.</summary>
        public static WakeGroup GroupOf(WakeCategory wake, double spanM) => wake switch
        {
            WakeCategory.Super => WakeGroup.A,
            WakeCategory.Heavy => spanM >= 60 ? WakeGroup.B : WakeGroup.C,
            WakeCategory.Medium => spanM >= 32 ? WakeGroup.D : WakeGroup.E,
            _ => WakeGroup.F,
        };

        public static WakeGroup GroupOf(AircraftDesign d) => d == null ? WakeGroup.D : GroupOf(d.Wake, d.SpanM);

        static int IcaoIndex(WakeCategory w) => w switch
        {
            WakeCategory.Light => 0,
            WakeCategory.Medium => 1,
            WakeCategory.Heavy => 2,
            _ => 3,
        };

        /// <summary>The wake distance on the final approach behind <paramref name="leader"/>, nautical miles (0: the radar minimum).</summary>
        public static double ArrivalNm(AircraftDesign leader, AircraftDesign follower, bool recat)
        {
            if (leader == null || follower == null) return 0;
            return recat
                ? RecatArrivalNm[(int)GroupOf(leader), (int)GroupOf(follower)]
                : IcaoArrivalNm[IcaoIndex(leader.Wake), IcaoIndex(follower.Wake)];
        }

        /// <summary>The wake time between departures behind <paramref name="leader"/>, seconds (0: the runway's own gap).</summary>
        public static double DepartureS(AircraftDesign leader, AircraftDesign follower, bool recat)
        {
            if (leader == null || follower == null) return 0;
            return recat
                ? RecatDepartureS[(int)GroupOf(leader), (int)GroupOf(follower)]
                : IcaoDepartureS[IcaoIndex(leader.Wake), IcaoIndex(follower.Wake)];
        }

        /// <summary>
        /// Seconds between two arrivals' touchdowns on one runway: the wake
        /// distance flown at the follower's approach speed, never less than
        /// <paramref name="baseS"/> (the runway's own gap). No leader known: the base.
        /// </summary>
        public static double ArrivalGapS(AircraftType leader, AircraftType follower, double baseS, AerodromeRules rules = null)
        {
            if (leader == null || follower == null) return baseS;
            double nm = ArrivalNm(leader.Design, follower.Design, (rules ?? AerodromeRules.Current).Runways.Recat);
            return Math.Max(baseS, nm * 1852 / Math.Max(1, follower.ApproachSpeed));
        }

        /// <summary>Seconds between two take-offs from one runway: the wake time, never less than <paramref name="baseS"/>. No leader known: the base.</summary>
        public static double DepartureGapS(AircraftType leader, AircraftType follower, double baseS, AerodromeRules rules = null)
        {
            if (leader == null || follower == null) return baseS;
            return Math.Max(baseS, DepartureS(leader.Design, follower.Design, (rules ?? AerodromeRules.Current).Runways.Recat));
        }

        /// <summary>
        /// Whether a take-off from one runway flies through the wake of one from
        /// the other (issue #1446; ICAO Doc 4444 §5.8.3), so that the departure
        /// gap (<see cref="DepartureGapS"/>) holds across the two: parallels
        /// closer than independent departures need, runways that cross, and
        /// others whose take-offs cross ahead, up to where the planes turn onto
        /// their routes (<see cref="FlightPlans.ClimbOutM"/> beyond the runway).
        /// </summary>
        public static bool DeparturesMeet(RunwayLink link, in Runway a, bool aFromA, in Runway b, bool bFromA)
        {
            if (RunwayLayout.SharesDepartures(link)) return true;
            if (RunwayLayout.AreParallel(a, b)) return false;
            a.Direction(aFromA, out double ax, out double az);
            b.Direction(bFromA, out double bx, out double bz);
            FlightPoint p = a.Start(aFromA), q = b.Start(bFromA);
            double den = ax * bz - az * bx, dx = q.X - p.X, dz = q.Z - p.Z;
            if (Math.Abs(den) < 1e-9) return false;
            double u = (dx * bz - dz * bx) / den, v = (dx * az - dz * ax) / den;
            return u >= 0 && v >= 0 && u <= a.Length + FlightPlans.ClimbOutM && v <= b.Length + FlightPlans.ClimbOutM;
        }

        /// <summary>
        /// The mean arrival gap over every pair of a fleet in equal shares,
        /// seconds (the capacity's wake mix, decision AC1); <paramref name="baseS"/>
        /// for an empty fleet.
        /// </summary>
        public static double MeanArrivalGapS(System.Collections.Generic.IReadOnlyList<AircraftDesign> fleet, double baseS, AerodromeRules rules = null)
        {
            if (fleet == null || fleet.Count == 0) return baseS;
            bool recat = (rules ?? AerodromeRules.Current).Runways.Recat;
            double sum = 0;
            foreach (AircraftDesign l in fleet)
            {
                foreach (AircraftDesign f in fleet)
                {
                    double nm = ArrivalNm(l, f, recat);
                    sum += Math.Max(baseS, nm * 1852 / ApproachSpeedMs(f));
                }
            }

            return sum / (fleet.Count * fleet.Count);
        }

        /// <summary>A design's approach speed, m/s (its knots; 140 kt when it gives none).</summary>
        static double ApproachSpeedMs(AircraftDesign d) => (d.ApproachKt > 0 ? d.ApproachKt : 140) * 1852 / 3600;
    }
}
