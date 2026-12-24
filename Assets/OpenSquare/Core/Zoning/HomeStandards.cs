using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Zoning
{
    /// <summary>How well a building's homes are looked after, step by step (<see cref="HomeStandards"/>). Saved as numbers: append only.</summary>
    public enum HomeLevel : byte
    {
        /// <summary>Something basic is missing: power, water or drains.</summary>
        Bare = 0,

        /// <summary>Power, water and drains.</summary>
        Basic = 1,

        /// <summary>A school and a doctor too.</summary>
        Everyday = 2,

        /// <summary>Public transport and shops within a walk too.</summary>
        Connected = 3,

        /// <summary>A park and safe streets too.</summary>
        Green = 4,

        /// <summary>Secondary or higher education, quiet and clean air too.</summary>
        Fine = 5,
    }

    /// <summary>What homes ask of their neighbourhood. Saved as a set of bits: append only.</summary>
    [Flags]
    public enum HomeNeeds : ushort
    {
        None = 0,
        Power = 1 << 0,
        Water = 1 << 1,
        Sewage = 1 << 2,
        School = 1 << 3,
        Healthcare = 1 << 4,
        Transit = 1 << 5,
        Shops = 1 << 6,
        Park = 1 << 7,
        Safety = 1 << 8,
        HigherSchool = 1 << 9,
        Quiet = 1 << 10,
        CleanAir = 1 << 11,
        All = (1 << 12) - 1,
    }

    /// <summary>Where a building's homes stand: their level, and how long they have earned the next one or lacked this one.</summary>
    public struct HomeStandardState
    {
        public HomeLevel Level;

        /// <summary>Months in a row the needs of a higher level have been met.</summary>
        public byte MonthsEarned;

        /// <summary>Months in a row a need of this level has been missing.</summary>
        public byte MonthsMissing;
    }

    /// <summary>
    /// Homes that improve when their needs are met (issue #660; docs/design/LAND.md,
    /// "Home standards"). A fixed ladder of five steps, each with its own needs; a
    /// building stands on the highest step whose needs, and those of every step
    /// below, are met. Owners take their time: a step up comes after some months of
    /// earning it, a step down only after longer without. Better homes please the
    /// people in them and let for a little more. Pure arithmetic.
    /// </summary>
    public static class HomeStandards
    {
        public const int Top = (int)HomeLevel.Fine;

        /// <summary>Months in a row a higher level must be earned before owners improve the homes.</summary>
        public const int MonthsToRise = 3;

        /// <summary>From then on, the chance each month that they do, out of 100: a street improves house by house.</summary>
        public const int RiseChancePercent = 25;

        /// <summary>Months in a row a need of the level must be missing before the homes lose it.</summary>
        public const int MonthsToFall = 6;

        /// <summary>Stops and shops this near, in a straight line, are within a walk of some 500 m.</summary>
        public const float WalkMetres = 400f;

        /// <summary>Streets with less crime than this (index, <c>Core.People.Crime</c>) feel safe.</summary>
        public const float SafeBelow = 20f;

        /// <summary>Homes with no more traffic noise than this, dB, are quiet.</summary>
        public const float QuietUpTo = 55f;

        /// <summary>Air with no more pollution than this is clean (as <c>Core.Air.AirPollution.HarmlessUpTo</c>).</summary>
        public const float CleanAirUpTo = 10f;

        /// <summary>Quality (points out of 100) each level adds to a home.</summary>
        public const int QualityPerLevel = 2;

        /// <summary>Rent, thousandths, each level adds: up to 5 % at the top.</summary>
        public const int RentPermillePerLevel = 10;

        static readonly HomeNeeds[] s_Needs =
        {
            HomeNeeds.None,
            HomeNeeds.Power | HomeNeeds.Water | HomeNeeds.Sewage,
            HomeNeeds.School | HomeNeeds.Healthcare,
            HomeNeeds.Transit | HomeNeeds.Shops,
            HomeNeeds.Park | HomeNeeds.Safety,
            HomeNeeds.HigherSchool | HomeNeeds.Quiet | HomeNeeds.CleanAir,
        };

        /// <summary>What a level asks for on top of the levels below it.</summary>
        public static HomeNeeds NeedsOf(HomeLevel level) => (int)level <= Top ? s_Needs[(int)level] : HomeNeeds.None;

        /// <summary>The highest level whose needs, and those of every level below, are met.</summary>
        public static HomeLevel Earned(HomeNeeds met)
        {
            int level = 0;
            while (level < Top && (s_Needs[level + 1] & ~met) == 0) level++;
            return (HomeLevel)level;
        }

        /// <summary>
        /// What homes on this level need next: what is missing of the level they are on or
        /// below it first (or they lose it), else what is missing of the next one; none at the
        /// top, or when the next level is earned and only time is wanting.
        /// </summary>
        public static HomeNeeds Missing(HomeLevel level, HomeNeeds met)
        {
            int upTo = Math.Min(Top, (int)level + 1);
            for (int l = 1; l <= upTo; l++)
            {
                HomeNeeds missing = s_Needs[l] & ~met;
                if (missing != 0) return missing;
            }

            return HomeNeeds.None;
        }

        /// <summary>The homes as first looked at: at once on the level they have earned (a new building, an older save).</summary>
        public static HomeStandardState First(HomeNeeds met) => new HomeStandardState { Level = Earned(met) };

        /// <summary>
        /// A month for one building, from a random number in [0, 1).
        /// <paramref name="neglected"/> ones (derelict, abandoned, burnt) never improve.
        /// </summary>
        public static HomeStandardState Step(HomeStandardState now, HomeNeeds met, bool neglected, float roll)
        {
            if ((int)now.Level > Top) now.Level = (HomeLevel)Top;
            HomeLevel earned = Earned(met);
            if (earned < now.Level)
            {
                now.MonthsEarned = 0;
                now.MonthsMissing = (byte)Math.Min(byte.MaxValue, now.MonthsMissing + 1);
                if (now.MonthsMissing < MonthsToFall) return now;
                return new HomeStandardState { Level = now.Level - 1 };
            }

            now.MonthsMissing = 0;
            if (earned == now.Level || neglected)
            {
                now.MonthsEarned = 0;
                return now;
            }

            now.MonthsEarned = (byte)Math.Min(byte.MaxValue, now.MonthsEarned + 1);
            if (now.MonthsEarned < MonthsToRise || roll * 100f >= RiseChancePercent) return now;
            return new HomeStandardState { Level = now.Level + 1 };
        }

        /// <summary>A home's quality out of 100: its building's state (<see cref="BuildingAgeing.HomeQuality"/>) and its standard.</summary>
        public static int HomeQuality(int conditionPermille, HomeLevel level) =>
            Math.Min(100, BuildingAgeing.HomeQuality(conditionPermille) + QualityPerLevel * Math.Min(Top, (int)level));

        /// <summary>What the standard does to a home's rent, thousandths: 1000 for bare homes, 1050 at the top.</summary>
        public static int RentPermille(HomeLevel level) => 1000 + RentPermillePerLevel * Math.Min(Top, (int)level);

        /// <summary>The single needs of a set, in the ladder's order.</summary>
        public static IEnumerable<HomeNeeds> Each(HomeNeeds needs)
        {
            for (int bit = 1; bit < (int)HomeNeeds.All + 1; bit <<= 1)
            {
                if (((int)needs & bit) != 0) yield return (HomeNeeds)bit;
            }
        }

        /// <summary>A level's name in English, for <see cref="Translations.T(string)"/>.</summary>
        public static string NameOf(HomeLevel level)
        {
            switch (level)
            {
                // TRANSLATORS: How well homes are served: the lowest of six steps, without power, water or drains. Short text: keep the translation short too
                case HomeLevel.Bare: return Translations.Mark("Bare homes");
                // TRANSLATORS: How well homes are served: the first step, with power, water and drains. Short text: keep the translation short too
                case HomeLevel.Basic: return Translations.Mark("Basic homes");
                // TRANSLATORS: How well homes are served: the second step, with a school and a doctor too. Short text: keep the translation short too
                case HomeLevel.Everyday: return Translations.Mark("Well-served homes");
                // TRANSLATORS: How well homes are served: the third step, with public transport and shops near by. Short text: keep the translation short too
                case HomeLevel.Connected: return Translations.Mark("Well-connected homes");
                // TRANSLATORS: How well homes are served: the fourth step, with parks and safe streets. Short text: keep the translation short too
                case HomeLevel.Green: return Translations.Mark("Homes by the park");
                // TRANSLATORS: How well homes are served: the highest step. Short text: keep the translation short too
                default: return Translations.Mark("Fine homes");
            }
        }

        /// <summary>A need's name in English, for <see cref="Translations.T(string)"/>.</summary>
        public static string NameOf(HomeNeeds need)
        {
            switch (need)
            {
                // TRANSLATORS: Something homes need. Short text: keep the translation short too
                case HomeNeeds.Power: return Translations.Mark("Electricity");
                // TRANSLATORS: Something homes need. Short text: keep the translation short too
                case HomeNeeds.Water: return Translations.Mark("Running water");
                // TRANSLATORS: Something homes need: sewers. Short text: keep the translation short too
                case HomeNeeds.Sewage: return Translations.Mark("Working drains");
                // TRANSLATORS: Something homes need: a primary school with places left. Short text: keep the translation short too
                case HomeNeeds.School: return Translations.Mark("A school with places");
                // TRANSLATORS: Something homes need: a clinic or hospital. Short text: keep the translation short too
                case HomeNeeds.Healthcare: return Translations.Mark("A doctor with places");
                // TRANSLATORS: Something homes need. Short text: keep the translation short too
                case HomeNeeds.Transit: return Translations.Mark("A stop within a walk");
                // TRANSLATORS: Something homes need. Short text: keep the translation short too
                case HomeNeeds.Shops: return Translations.Mark("Shops within a walk");
                // TRANSLATORS: Something homes need. Short text: keep the translation short too
                case HomeNeeds.Park: return Translations.Mark("A park or somewhere to go out");
                // TRANSLATORS: Something homes need: little crime. Short text: keep the translation short too
                case HomeNeeds.Safety: return Translations.Mark("Safe streets");
                // TRANSLATORS: Something homes need. Short text: keep the translation short too
                case HomeNeeds.HigherSchool: return Translations.Mark("A secondary school or university");
                // TRANSLATORS: Something homes need: little traffic noise. Short text: keep the translation short too
                case HomeNeeds.Quiet: return Translations.Mark("Quiet streets");
                // TRANSLATORS: Something homes need. Short text: keep the translation short too
                case HomeNeeds.CleanAir: return Translations.Mark("Clean air");
                default: return string.Empty;
            }
        }
    }

    /// <summary>Places on the ground asked "is there one within so far of here?" many times: kept in squares of that size.</summary>
    public sealed class NearbyPlaces
    {
        readonly float m_Metres;
        readonly Dictionary<(int, int), List<(float X, float Z)>> m_Squares = new Dictionary<(int, int), List<(float X, float Z)>>();

        public NearbyPlaces(float metres)
        {
            m_Metres = Math.Max(1f, metres);
        }

        public int Count { get; private set; }

        (int, int) SquareOf(float x, float z) => ((int)Math.Floor(x / m_Metres), (int)Math.Floor(z / m_Metres));

        public void Add(float x, float z)
        {
            (int, int) square = SquareOf(x, z);
            if (!m_Squares.TryGetValue(square, out List<(float X, float Z)> list)) m_Squares[square] = list = new List<(float X, float Z)>();
            list.Add((x, z));
            Count++;
        }

        /// <summary>Whether one stands within the distance of a point.</summary>
        public bool Any(float x, float z)
        {
            (int sx, int sz) = SquareOf(x, z);
            for (int i = sx - 1; i <= sx + 1; i++)
            {
                for (int k = sz - 1; k <= sz + 1; k++)
                {
                    if (!m_Squares.TryGetValue((i, k), out List<(float X, float Z)> list)) continue;
                    foreach ((float px, float pz) in list)
                    {
                        float dx = px - x, dz = pz - z;
                        if (dx * dx + dz * dz <= m_Metres * m_Metres) return true;
                    }
                }
            }

            return false;
        }
    }
}
