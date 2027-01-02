using System;

namespace OpenSquare.Core.People
{
    /// <summary>
    /// How the first residents of a small town arrive (issue #975, the alpha bar). Newcomers are placed once
    /// a calendar month, and at the default pace a month is an hour of play, so a new town would have no
    /// resident for the first hour whatever the player built. While a town has fewer than
    /// <see cref="SmallTownResidents"/> residents they are looked for every day instead, the month's share
    /// (<c>NewcomerShare</c>, a quarter of the attractive vacant homes) cut into <see cref="DaysPerMonth"/> days;
    /// from there on the monthly step does it, as it always did. The monthly step leaves newcomers out while
    /// the daily phase applies, so a month's share is never counted twice. Unity-free; the draws are a pure
    /// function of the world seed and the day, so every machine of a shared game agrees.
    /// </summary>
    public static class EarlyNewcomers
    {
        /// <summary>
        /// The daily phase ends at this many residents: a town that size has years of streets behind it and
        /// the month's batch is no longer felt. Small enough that every grown city, scenario town and saved
        /// game of any size keeps its monthly arrivals.
        /// </summary>
        public const int SmallTownResidents = 500;

        /// <summary>A month of the calendar is 30 days (<c>CalendarPace.MonthPerHour</c>).</summary>
        public const int DaysPerMonth = 30;

        /// <summary>
        /// With fewer residents than this, an attractive town takes at least one household a day while it has
        /// a vacant home: the first street of homes fills as it is built, as the stand-in rule of docs/PEOPLE.md
        /// says ("people arrive as soon as the first homes are built").
        /// </summary>
        public const int FirstResidents = 20;

        /// <summary>Attraction (0 to 100) under which nobody comes; the same bar the monthly step uses for its minimum of one.</summary>
        public const int MinAttraction = 30;

        /// <summary>The worst quality of life a young town is judged by: nobody expects mains, sewers and services of its first streets.</summary>
        public const int YoungTownQuality = 35;

        /// <summary>From this many residents on a town is judged by its homes' quality of life as it is.</summary>
        public const int GrownTownResidents = 2000;

        /// <summary>
        /// The quality of life a town is weighed by, 0 to 100, from its homes' <paramref name="average"/> (issue #1865):
        /// at least <see cref="YoungTownQuality"/> up to <see cref="SmallTownResidents"/> residents, so a town still without
        /// services grows slower but does grow; that allowance fades evenly to nothing at <see cref="GrownTownResidents"/>.
        /// </summary>
        public static int JudgedQuality(int average, int residents)
        {
            int left = GrownTownResidents - Math.Max(residents, SmallTownResidents);
            int least = left <= 0 ? 0 : YoungTownQuality * left / (GrownTownResidents - SmallTownResidents);
            return Math.Max(average, least);
        }

        /// <summary>Whether a town of this many residents is looked for daily.</summary>
        public static bool Applies(int residents) => residents < SmallTownResidents;

        /// <summary>
        /// The households wanted today, from the month's share <paramref name="monthlyShare"/> (before any
        /// minimum): its day's part, the whole days' worth and the remainder as a chance of one more, decided
        /// by the seed and the day; at least one when the town is attractive and has under
        /// <see cref="FirstResidents"/> residents; never more than the vacant homes.
        /// </summary>
        public static int DailyWanted(int monthlyShare, int attraction, int residents, int vacantHomes, uint worldSeed, long day)
        {
            if (vacantHomes <= 0 || attraction < MinAttraction || monthlyShare < 0)
            {
                return 0;
            }

            int wanted = monthlyShare / DaysPerMonth;
            int remainder = monthlyShare % DaysPerMonth;
            if (remainder > 0 && Draw(worldSeed, day) % DaysPerMonth < (uint)remainder)
            {
                wanted++;
            }

            if (wanted < 1 && residents < FirstResidents)
            {
                wanted = 1;
            }

            return Math.Min(wanted, vacantHomes);
        }

        /// <summary>A number from the seed and the day (splitmix64), the same on every machine.</summary>
        public static uint Draw(uint worldSeed, long day)
        {
            ulong z = ((ulong)worldSeed << 32) ^ (ulong)day ^ 0x9E3779B97F4A7C15UL;
            z += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return (uint)((z ^ (z >> 31)) >> 16);
        }
    }
}
