using System;
using OpenSquare.Core.Calendar;

namespace OpenSquare.Core.Traffic
{
    /// <summary>
    /// How much of a day's traffic is on the road at once (issues #1949 and #1783; docs/design/TRAFFIC.md, "A vehicle stands
    /// for several"). An hour of play has all of a calendar day's trips or more, and a street carries an hour's: so only the
    /// share of the busiest hour drives, and each vehicle drawn stands for the others (<c>TrafficAgent.StandsFor</c>). The
    /// ruleset gives the share, <c>traffic.busy_hour_share</c>, for cars and for lorries, by country. Without a ruleset, and
    /// in tests, all drive.
    /// </summary>
    public static class BusyHour
    {
        /// <summary>All of a day's trips, in thousandths: nobody is left out.</summary>
        public const int All = 1000;

        /// <summary>The smallest share a ruleset may give, in thousandths.</summary>
        public const int Least = 10;

        static CountryRule<int> s_Cars = new CountryRule<int>(All);
        static CountryRule<int> s_Lorries = new CountryRule<int>(All);

        /// <summary>Sets the shares in force, in thousandths; null: all drive.</summary>
        public static void Set(CountryRule<int> cars, CountryRule<int> lorries)
        {
            s_Cars = cars ?? new CountryRule<int>(All);
            s_Lorries = lorries ?? new CountryRule<int>(All);
        }

        public static void Clear() => Set(null, null);

        /// <summary>The share of a day's car trips that drives here, in thousandths: the ruleset's country's, else the open map's (<see cref="MotorcycleRules.Country"/>).</summary>
        public static int CarsPermille => s_Cars.For(MotorcycleRules.Country);

        /// <summary>The same for vans and lorries.</summary>
        public static int LorriesPermille => s_Lorries.For(MotorcycleRules.Country);

        /// <summary>
        /// How many real vehicles one drawn stands for where an hour of play has <paramref name="days"/> calendar days
        /// (<see cref="TripSampling.SampleEvery(CalendarPace)"/>) and <paramref name="permille"/> of a day's trips drive, at a
        /// simulation detail: whole, the nearest, and at least 1.
        /// </summary>
        public static int RealPerDrawn(int days, int permille, SimulationDetail detail = SimulationDetail.Full)
        {
            long share = Math.Min(All, Math.Max(Least, permille));
            long real = (Math.Max(1L, days) * All + share / 2) / share;
            return (int)Math.Min(int.MaxValue, Math.Max(1L, real) * SimulationDetails.TripFactor(detail));
        }
    }
}
