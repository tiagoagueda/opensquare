using System;
using OpenSquare.Core.Calendar;

namespace OpenSquare.Core.Sky
{
    /// <summary>
    /// How the flow of a climate's rivers goes through the year (issue #1819),
    /// for what they bring in from beyond the map: twelve monthly shares,
    /// thousandths of the yearly mean, from a monthly water balance after
    /// Thornthwaite and Mather's (1955): rain and melting snow less what the
    /// warmth evaporates, through a soil that must fill first and springs that
    /// go on after the rain. So a monsoon river floods in its summer, a
    /// snow-fed one at the thaw, a Mediterranean one in winter, and the seasons
    /// turn round in the south. Sums and products only, the same on every machine.
    /// </summary>
    public static class RiverRegime
    {
        /// <summary>Potential evaporation, mm a month for each degree above freezing up to 30: Holdridge's (1967) 58.93 mm a year.</summary>
        public const double EvaporationPerDegree = 58.93 / 12;

        /// <summary>Water the soil holds for plants before any runs off, mm (Thornthwaite and Mather's moderately deep-rooted loam).</summary>
        const double SoilMm = 150;

        /// <summary>Snow a degree above freezing melts in a month, mm (some 3 mm a day).</summary>
        const double MeltPerDegree = 90;

        /// <summary>Share of rain and melt that runs off at once whatever the soil, from rock, streets and wet banks.</summary>
        const double Quick = 0.05;

        /// <summary>
        /// The month is taken in weeks: as the soil fills, a growing share of
        /// what falls runs off, the square of how full it is (the HBV model's
        /// soil routine, Bergström 1976, with its usual exponent), for a
        /// month's rain comes in showers on hills and hollows, not all at once.
        /// </summary>
        const int Weeks = 4;

        /// <summary>Share of the surplus that goes by springs, and what they give of their store in a month.</summary>
        const double SpringShare = 0.6, SpringOutflow = 0.3;

        /// <summary>The least a month has: deep springs, lakes and reservoirs upstream keep a river that reaches the map going.</summary>
        const int LeastPermille = 150;

        /// <summary>
        /// The least in a dry land (<see cref="IsDry"/>). A river that reaches a desert town comes from wetter land far
        /// off, whose seasons its own sky does not tell, and nearly always by way of large dams (the Nile, the Colorado,
        /// the Orange, the Euphrates). An assumption, not a measurement: half the mean, at which a river intake still
        /// takes all it may (<see cref="Utilities.UtilityCatalog.SeasonalPermille"/>).
        /// </summary>
        const int LeastPermilleDry = 500;

        static Climate s_Of;
        static int[] s_Shares;
        static double s_RunoffMm;

        /// <summary>What runs off this climate's land in a year, mm, by the same balance: some 200 in Lisbon, ten times that in Bergen.</summary>
        public static double RunoffMmPerYear(Climate climate)
        {
            Shares(climate);
            return s_RunoffMm;
        }

        /// <summary>The flow at a moment, thousandths of the yearly mean.</summary>
        public static int Permille(Climate climate, long calendarMs) => Shares(climate)[GameCalendar.ToDate(calendarMs).Month - 1];

        /// <summary>The driest month's share.</summary>
        public static int Driest(Climate climate)
        {
            int driest = int.MaxValue;
            foreach (int share in Shares(climate)) driest = Math.Min(driest, share);
            return driest;
        }

        /// <summary>The twelve shares, January first; their mean is 1000 to a rounding. A climate without any runoff has them all alike.</summary>
        public static int[] Shares(Climate climate)
        {
            climate ??= ClimateCatalog.Lisbon;
            if (!ReferenceEquals(climate, s_Of))
            {
                s_Shares = Balance(climate, out s_RunoffMm);
                s_Of = climate;
            }

            return s_Shares;
        }

        /// <summary>
        /// The year's rain over what its warmth could evaporate: under 0.5 the
        /// land is dry (Holdridge's semi-arid provinces and drier), and its
        /// smaller streams and lakes hold water only after rain.
        /// </summary>
        public static double Wetness(Climate climate)
        {
            double rain = 0, evaporation = 0;
            for (int m = 0; m < 12; m++)
            {
                rain += climate.Precipitation[m];
                evaporation += Evaporation(climate, m);
            }

            return evaporation > 0 ? rain / evaporation : double.PositiveInfinity;
        }

        /// <summary>Whether a place is dry (<see cref="Wetness"/>).</summary>
        public static bool IsDry(Climate climate) => climate != null && Wetness(climate) < 0.5;

        static double Evaporation(Climate climate, int month) => EvaporationPerDegree * Math.Max(0, Math.Min(30, climate.MeanTemperature[month]));

        static int[] Balance(Climate climate, out double year)
        {
            var flow = new double[12];
            double snow = 0, soil = 0, springs = 0;
            // Some years for the stores to settle; the last one counts.
            for (int i = 0; i < 12 * 12; i++)
            {
                int m = i % 12;
                double t = climate.MeanTemperature[m], fallen = climate.Precipitation[m];
                double asSnow = fallen * Math.Max(0, Math.Min(1, (3 - t) / 6));
                snow += asSnow;
                double melt = Math.Min(snow, MeltPerDegree * Math.Max(0, t + 1)); // the month has warmer days than its mean
                snow -= melt;
                double water = fallen - asSnow + melt, quick = water * Quick, dry = Evaporation(climate, m);
                water -= quick;
                double surplus = 0;
                for (int week = 0; week < Weeks; week++)
                {
                    double full = soil / SoilMm, run = water / Weeks * full * full;
                    soil += water / Weeks - run;
                    // The drier the soil, the harder it gives.
                    soil -= Math.Min(soil, dry / Weeks * Math.Min(1, soil / SoilMm));
                    double over = Math.Max(0, soil - SoilMm);
                    soil -= over;
                    surplus += run + over;
                }

                springs += surplus * SpringShare;
                double spring = springs * SpringOutflow;
                springs -= spring;
                flow[m] = quick + surplus * (1 - SpringShare) + spring;
            }

            year = 0;
            foreach (double f in flow) year += f;
            int least = IsDry(climate) ? LeastPermilleDry : LeastPermille;
            var shares = new int[12];
            for (int m = 0; m < 12; m++)
            {
                double share = year > 0.1 ? flow[m] * 12 / year : 1;
                shares[m] = least + (int)Math.Round((1000 - least) * share);
            }

            return shares;
        }
    }
}
