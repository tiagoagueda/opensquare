using System;
using System.Collections.Generic;
using OpenSquare.Core.Sky;

namespace OpenSquare.Core.Air
{
    /// <summary>How well a runway suits an aircraft (decision AR1, <see cref="RunwayPerformance.Fit"/>).</summary>
    public enum RunwayFit : byte
    {
        /// <summary>Long enough at full weight.</summary>
        Full,

        /// <summary>Long enough only with a payload or range cut (from <see cref="AerodromeRules.PayloadCutShare"/> of the corrected length): a warning.</summary>
        PayloadCut,

        /// <summary>Too short: the type is refused.</summary>
        TooShort,
    }

    /// <summary>
    /// A runway's length and wind against the aircraft (issue #1415, decisions
    /// AR1, AR2 and AR5; docs/AVIATION.md "Runway"): the take-off length an
    /// aircraft needs corrected for elevation, temperature and slope (Doc 9157
    /// Part 1 [K]), the share of the time the runways can be used in the map's
    /// wind (Annex 14 §3.1.1), and the frost days that hold departures without
    /// a de-icing pad. The wind rose and frost come from the map's monthly
    /// climate normals (<see cref="Climate"/>), so every machine gets the same.
    /// </summary>
    public static class RunwayPerformance
    {
        /// <summary>The standard atmosphere's temperature at an elevation, °C (15 °C at sea level, 6.5 °C colder a km).</summary>
        public static double IsaTemperature(double elevationM) => 15 - 0.0065 * Math.Max(0, elevationM);

        /// <summary>
        /// The aerodrome reference temperature, °C (Annex 14 §2.4): the mean of the
        /// daily maxima of the hottest month, at the aerodrome's elevation (the
        /// climate's station height corrected by the lapse rate); the standard
        /// atmosphere's without a climate.
        /// </summary>
        public static double ReferenceTemperature(Climate climate, double elevationM)
        {
            if (climate == null) return IsaTemperature(elevationM);
            double hottest = double.MinValue;
            for (int m = 0; m < 12; m++) hottest = Math.Max(hottest, climate.MeanTemperature[m] + climate.DailyRange[m] * 0.5);
            return hottest - Climate.LapseRatePerMetre * (elevationM - climate.StationHeight);
        }

        /// <summary>
        /// The take-off length an aircraft of <paramref name="fieldLengthM"/>
        /// (sea level, standard day) needs here, metres: × (1 + 7 % per 300 m of
        /// elevation) × (1 + 1 % per °C of reference temperature above the
        /// standard atmosphere's) × (1 + 10 % per percent of the runway's
        /// effective slope) (the rules' factors).
        /// </summary>
        public static double RequiredLength(double fieldLengthM, double elevationM, double referenceTempC, double slopePct, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            double elev = 1 + r.ElevationPctPer300M / 100 * Math.Max(0, elevationM) / 300;
            double temp = 1 + r.TemperaturePctPerC / 100 * Math.Max(0, referenceTempC - IsaTemperature(elevationM));
            double slope = 1 + r.SlopePctPerPct / 100 * Math.Abs(slopePct);
            return fieldLengthM * elev * temp * slope;
        }

        /// <summary>How a runway of <paramref name="runwayM"/> suits an aircraft that needs <paramref name="requiredM"/> (decision AR1).</summary>
        public static RunwayFit Fit(double runwayM, double requiredM, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            if (runwayM + 1e-6 >= requiredM) return RunwayFit.Full;
            return runwayM + 1e-6 >= requiredM * r.PayloadCutShare ? RunwayFit.PayloadCut : RunwayFit.TooShort;
        }

        // ---------------------------------------------------------------- wind

        /// <summary>Directions and speeds the wind rose is summed over.</summary>
        const int Sectors = 72, SpeedSteps = 40;

        /// <summary>
        /// The share of the year (0 to 1) a runway on <paramref name="headingDeg"/>
        /// can be used by aircraft that take <paramref name="crosswindKt"/> of
        /// crosswind, in the climate's wind (decision AR2). The wind rose is drawn
        /// from each month's mean speed and the direction it usually blows from
        /// [E]: 60 % from within 45° of that direction, the rest from anywhere;
        /// the speed a Rayleigh spread round the month's mean. A runway is
        /// used either way, so only the wind across it counts. Without a climate, 1.
        /// </summary>
        public static double Usability(Climate climate, double headingDeg, double crosswindKt)
        {
            if (climate == null) return 1;
            double limit = crosswindKt * 1852 / 3600;
            double used = 0, total = 0;
            for (int m = 0; m < 12; m++)
            {
                double mean = Math.Max(0.1, climate.WindSpeed[m]);
                double sigma = mean / Math.Sqrt(Math.PI / 2);     // Rayleigh: mean = sigma √(π/2)
                double top = mean * 4;
                for (int k = 0; k < Sectors; k++)
                {
                    double from = (k + 0.5) * 360.0 / Sectors;
                    double off = Math.Abs(Wrap(from - climate.WindFrom[m]));
                    double weight = 0.4 / Sectors + (off <= 45 ? 0.6 / (Sectors * 90.0 / 360.0) : 0);
                    double across = Math.Abs(Math.Sin((from - headingDeg) * Math.PI / 180));
                    for (int j = 0; j < SpeedSteps; j++)
                    {
                        double v0 = top * j / SpeedSteps, v1 = top * (j + 1) / SpeedSteps;
                        double p = Math.Exp(-v0 * v0 / (2 * sigma * sigma)) - Math.Exp(-v1 * v1 / (2 * sigma * sigma));
                        double w = Climate.DaysInMonth[m] * weight * p;
                        total += w;
                        if ((v0 + v1) * 0.5 * across <= limit) used += w;
                    }
                }
            }

            return total > 0 ? Math.Min(1, used / total) : 1;
        }

        /// <summary>
        /// The share of the time a system of runways is usable (issue #1419;
        /// Annex 14's 95 % is for the system, not each runway): the wind any of
        /// them takes within its own crosswind limit, knots, by heading.
        /// </summary>
        public static double Usability(Climate climate, IReadOnlyList<(double headingDeg, double crosswindKt)> runways)
        {
            if (climate == null || runways == null || runways.Count == 0) return 1;
            if (runways.Count == 1) return Usability(climate, runways[0].headingDeg, runways[0].crosswindKt);
            double used = 0, total = 0;
            for (int m = 0; m < 12; m++)
            {
                double mean = Math.Max(0.1, climate.WindSpeed[m]);
                double sigma = mean / Math.Sqrt(Math.PI / 2);
                double top = mean * 4;
                for (int k = 0; k < Sectors; k++)
                {
                    double from = (k + 0.5) * 360.0 / Sectors;
                    double off = Math.Abs(Wrap(from - climate.WindFrom[m]));
                    double weight = 0.4 / Sectors + (off <= 45 ? 0.6 / (Sectors * 90.0 / 360.0) : 0);
                    for (int j = 0; j < SpeedSteps; j++)
                    {
                        double v0 = top * j / SpeedSteps, v1 = top * (j + 1) / SpeedSteps;
                        double p = Math.Exp(-v0 * v0 / (2 * sigma * sigma)) - Math.Exp(-v1 * v1 / (2 * sigma * sigma));
                        double w = Climate.DaysInMonth[m] * weight * p;
                        total += w;
                        foreach ((double heading, double kt) in runways)
                        {
                            double across = Math.Abs(Math.Sin((from - heading) * Math.PI / 180));
                            if ((v0 + v1) * 0.5 * across <= kt * 1852 / 3600)
                            {
                                used += w;
                                break;
                            }
                        }
                    }
                }
            }

            return total > 0 ? Math.Min(1, used / total) : 1;
        }

        /// <summary>
        /// The share of the year (0 to 1) a runway is used from its end A, heading
        /// <paramref name="headingDeg"/>, in the climate's wind (issue #1436): the planes
        /// turn it round when the wind behind them passes <see cref="FlightPlans.TailwindLimit"/>
        /// and leave it as it is otherwise, so its share is that of the turns to it. The
        /// wind rose is <see cref="Usability(Climate, double, double)"/>'s. Half without a climate.
        /// </summary>
        public static double FromAShare(Climate climate, double headingDeg)
        {
            if (climate == null) return 0.5;
            double toA = 0, toB = 0;
            for (int m = 0; m < 12; m++)
            {
                double mean = Math.Max(0.1, climate.WindSpeed[m]);
                double sigma = mean / Math.Sqrt(Math.PI / 2);
                for (int k = 0; k < Sectors; k++)
                {
                    double from = (k + 0.5) * 360.0 / Sectors;
                    double off = Math.Abs(Wrap(from - climate.WindFrom[m]));
                    double weight = 0.4 / Sectors + (off <= 45 ? 0.6 / (Sectors * 90.0 / 360.0) : 0);
                    double head = Math.Cos((from - headingDeg) * Math.PI / 180);
                    if (Math.Abs(head) < 1e-6) continue;
                    // The share of the time (Rayleigh) the wind along the runway passes the limit.
                    double v = FlightPlans.TailwindLimit / Math.Abs(head);
                    double p = Climate.DaysInMonth[m] * weight * Math.Exp(-v * v / (2 * sigma * sigma));
                    if (head > 0) toA += p;
                    else toB += p;
                }
            }

            return toA + toB > 1e-12 ? toA / (toA + toB) : 0.5;
        }

        static double Wrap(double degrees)
        {
            double d = degrees % 360;
            if (d > 180) d -= 360;
            if (d < -180) d += 360;
            return d;
        }

        // ---------------------------------------------------------------- frost

        /// <summary>
        /// The frost days of a year at an elevation (decision AR5): each month's
        /// share of days whose minimum falls below 0 °C, the minimum spread
        /// normally (3 °C [E]) round the mean daily minimum; none without a climate.
        /// </summary>
        public static double FrostDays(Climate climate, double elevationM)
        {
            if (climate == null) return 0;
            double days = 0;
            for (int m = 0; m < 12; m++)
            {
                double min = climate.MeanTemperature[m] - climate.DailyRange[m] * 0.5 - Climate.LapseRatePerMetre * (elevationM - climate.StationHeight);
                days += Climate.DaysInMonth[m] * NormalBelow(-min / 3.0);
            }

            return days;
        }

        /// <summary>The share of a standard normal below <paramref name="z"/> (Abramowitz and Stegun 7.1.26, good to 1e-7).</summary>
        static double NormalBelow(double z)
        {
            double t = 1 / (1 + 0.3275911 * Math.Abs(z) / Math.Sqrt(2));
            double y = 1 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-z * z / 2);
            return z >= 0 ? 0.5 * (1 + y) : 0.5 * (1 - y);
        }

        /// <summary>
        /// Minutes a departure is held on average for de-icing at its stand
        /// (decision AR5): the rules' delay on the year's share of frost days;
        /// none with a de-icing pad.
        /// </summary>
        public static double DeIcingDelayMinutes(double frostDays, bool pad, AerodromeRules rules = null) =>
            pad ? 0 : (rules ?? AerodromeRules.Current).DeIcingDelayMin * Math.Max(0, Math.Min(365, frostDays)) / 365.0;
    }
}
