using System;
using System.Collections.Generic;
using Unity.Entities;

namespace OpenSquare.Core.People
{
    /// <summary>
    /// The figures a game's people live by (issue #1870): births, lifespans,
    /// households, schools, retirement and faith of the map's country, chosen
    /// once when a new game starts (<see cref="PeopleCatalog.For"/>) and kept in
    /// the save, so a package that changes its figures never changes a running
    /// city. A component of the people singleton, beside
    /// <see cref="PeopleSettings"/>, whose percentages still scale it.
    ///
    /// <para>Whole numbers only, one after the other in the order of
    /// <see cref="PeopleKeys.All"/> (docs/RULESETS.md "People"); new ones go at
    /// the end, so the count in a save says which it has.</para>
    /// </summary>
    public struct PeopleFigures : IComponentData, IEquatable<PeopleFigures>
    {
        /// <summary>Numbers in the struct: <see cref="BuiltIn"/>, <see cref="CountryCode"/> and the figures.</summary>
        public const int Count = First + 48;

        /// <summary>Where the figures start, after the two that say where they come from.</summary>
        public const int First = 2;

        /// <summary>
        /// 1 for a city of before these figures: it keeps the rules and tables
        /// it grew up with (Portugal's, <see cref="Demography"/>), whatever the
        /// figures here say. 0 for every new game.
        /// </summary>
        public int BuiltIn;

        /// <summary>The country the figures are of, its two letters as a number (<see cref="Country"/>); 0 for the world's or the built-in ones.</summary>
        public int CountryCode;

        /// <summary>Life expectancy at birth, tenths of a year.</summary>
        public int LifeMen, LifeWomen;

        /// <summary>Births a year per 1,000 women of 15 to 19, 20 to 24, and so on to 45 to 49.</summary>
        public int Births15, Births20, Births25, Births30, Births35, Births40, Births45;

        /// <summary>Residents by age, percent (100 in all).</summary>
        public int Ages0To14, Ages15To24, Ages25To44, Ages45To64, Ages65To79, Ages80Up;

        /// <summary>Births less deaths a year, per 10,000 residents.</summary>
        public int NaturalChange;

        /// <summary>Households by kind, percent (100 in all).</summary>
        public int KindOnePerson, KindCouple, KindCoupleWithChildren, KindSingleParent, KindOther;

        /// <summary>Households by number of members, percent (100 in all).</summary>
        public int Size1, Size2To3, Size4To5, Size6Up;

        /// <summary>Average members of a household, hundredths.</summary>
        public int HouseholdSize;

        /// <summary>Ages at which school starts, upper secondary school starts, school ends and a degree is done.</summary>
        public int SchoolStart, UpperSecondaryStart, SchoolEnd, DegreeEnd;

        /// <summary>Education of adults, percent; the rest have basic schooling.</summary>
        public int Tertiary25To34, Secondary25To34, None25To34;
        public int Tertiary35To54, Secondary35To54, None35To54;
        public int Tertiary55Up, Secondary55Up, None55Up;

        /// <summary>Age of leaving the parents' home, tenths of a year.</summary>
        public int LeavingHome;

        /// <summary>Retirement age, tenths of a year.</summary>
        public int RetirementMen, RetirementWomen;

        /// <summary>People who are religious, percent.</summary>
        public int Religious;

        /// <summary>Homes that are somebody's usual home, percent.</summary>
        public int HomesLivedIn;

        /// <summary>
        /// The long school holidays and the second ones, mostly at the year's end but not everywhere, month * 100 + day,
        /// inclusive; all 0 where nobody knows them. Ask <see cref="IsSchoolBreak"/>: either may run over new year, and
        /// they may overlap or be the same.
        /// </summary>
        public int SummerFrom, SummerTo, YearEndFrom, YearEndTo;

        /// <summary>Whether the country's schools are closed for a long break on a day; false on all days where nobody knows them.</summary>
        public readonly bool IsSchoolBreak(int month, int day)
        {
            int date = month * 100 + day;
            return Within(date, SummerFrom, SummerTo) || Within(date, YearEndFrom, YearEndTo);
        }

        /// <summary>Whether a day is in a range of days, ends included; one that ends before it starts runs over 31 December.</summary>
        static bool Within(int date, int from, int to)
        {
            if (from == 0 || to == 0) return false;
            return from <= to ? date >= from && date <= to : date >= from || date <= to;
        }

        /// <summary>
        /// What a city of before these figures has: Portugal around 2022, as the
        /// game's own rules have it. Also what fills in for a figure neither the
        /// country nor the world's table gives.
        /// </summary>
        public static PeopleFigures Default => new PeopleFigures
        {
            BuiltIn = 1,
            LifeMen = 780, LifeWomen = 835,
            Births15 = 7, Births20 = 30, Births25 = 63, Births30 = 95, Births35 = 70, Births40 = 19, Births45 = 2,
            Ages0To14 = 13, Ages15To24 = 10, Ages25To44 = 24, Ages45To64 = 29, Ages65To79 = 17, Ages80Up = 7,
            NaturalChange = -20,
            KindOnePerson = 25, KindCouple = 26, KindCoupleWithChildren = 32, KindSingleParent = 11, KindOther = 6,
            Size1 = 25, Size2To3 = 55, Size4To5 = 18, Size6Up = 2,
            HouseholdSize = 249,
            SchoolStart = 6, UpperSecondaryStart = 15, SchoolEnd = 18, DegreeEnd = 22,
            Tertiary25To34 = 40, Secondary25To34 = 37, None25To34 = 0,
            Tertiary35To54 = 27, Secondary35To54 = 29, None35To54 = 1,
            Tertiary55Up = 11, Secondary55Up = 15, None55Up = 10,
            LeavingHome = 290,
            RetirementMen = 660, RetirementWomen = 660,
            Religious = 70,
            HomesLivedIn = 69,
        };

        /// <summary>One of the numbers by its place (0 to <see cref="Count"/> - 1).</summary>
        public unsafe int this[int index]
        {
            readonly get
            {
                if ((uint)index >= Count) return 0;
                fixed (int* first = &BuiltIn) return first[index];
            }

            set
            {
                if ((uint)index >= Count) return;
                fixed (int* first = &BuiltIn) first[index] = value;
            }
        }

        /// <summary>The ISO 3166 code of the country the figures are of; empty for the world's or the built-in ones.</summary>
        public string Country
        {
            readonly get => CountryCode == 0 ? string.Empty : new string(new[] { (char)(CountryCode >> 8), (char)(CountryCode & 0xFF) });
            set => CountryCode = PeopleKeys.IsCountry(value) ? (value[0] << 8) | value[1] : 0;
        }

        /// <summary>The figures with every key that is not sound (a damaged save's) put back to <see cref="Default"/>'s.</summary>
        public readonly PeopleFigures Sound()
        {
            PeopleFigures f = this, known = Default;
            f.BuiltIn = BuiltIn == 0 ? 0 : 1;
            char a = (char)((CountryCode >> 8) & 0xFFFF), b = (char)(CountryCode & 0xFF);
            if (a < 'A' || a > 'Z' || b < 'A' || b > 'Z') f.CountryCode = 0;
            foreach (PeopleKey key in PeopleKeys.All)
            {
                if (key.Problem(key.Of(f)) != null) key.Put(ref f, key.Of(known));
            }

            return f;
        }

        public readonly bool Equals(PeopleFigures other)
        {
            for (int i = 0; i < Count; i++)
            {
                if (this[i] != other[i]) return false;
            }

            return true;
        }

        public override readonly bool Equals(object obj) => obj is PeopleFigures f && Equals(f);

        public override readonly int GetHashCode()
        {
            int hash = 17;
            for (int i = 0; i < Count; i++) hash = unchecked(hash * 31 + this[i]);
            return hash;
        }
    }

    /// <summary>One key of a table of people: its name, where its numbers stand in <see cref="PeopleFigures"/> and what they may be.</summary>
    public sealed class PeopleKey
    {
        /// <summary>What a key's numbers must be together.</summary>
        public enum Rule : byte
        {
            Any,

            /// <summary>Shares that make 100.</summary>
            Whole,

            /// <summary>Shares that make at most 100.</summary>
            Part,

            /// <summary>Each more than the one before.</summary>
            Rising,

            /// <summary>Days as month * 100 + day, or all 0 for none.</summary>
            Days,
        }

        public readonly string Name;
        public readonly int Offset, Length, Min, Max;
        public readonly Rule Together;

        internal PeopleKey(string name, int offset, int length, int min, int max, Rule together)
        {
            Name = name;
            Offset = offset;
            Length = length;
            Min = min;
            Max = max;
            Together = together;
        }

        public int[] Of(in PeopleFigures figures)
        {
            var values = new int[Length];
            for (int i = 0; i < Length; i++) values[i] = figures[Offset + i];
            return values;
        }

        public void Put(ref PeopleFigures figures, int[] values)
        {
            for (int i = 0; i < Length; i++) figures[Offset + i] = values[i];
        }

        /// <summary>Why these numbers are not sound for the key; null when they are.</summary>
        public string Problem(int[] values)
        {
            if (values == null || values.Length != Length) return $"'{Name}' must have {Length} whole number{(Length == 1 ? string.Empty : "s")}";
            int sum = 0;
            bool none = true;
            foreach (int v in values) none &= v == 0;
            if (Together == Rule.Days && none) return null;
            for (int i = 0; i < Length; i++)
            {
                int v = values[i];
                if (v < Min || v > Max) return $"'{Name}' must be from {Min} to {Max}";
                if (Together == Rule.Rising && i > 0 && v <= values[i - 1]) return $"'{Name}' must rise from each to the next";
                // 2000 is a leap year, so 29 February is a day.
                if (Together == Rule.Days && (v / 100 < 1 || v / 100 > 12 || v % 100 < 1 || v % 100 > DateTime.DaysInMonth(2000, v / 100))) return $"'{Name}' must be days as month * 100 + day, such as 701";
                sum += v;
            }

            if (Together == Rule.Whole && sum != 100) return $"'{Name}' must add up to 100, not {sum}";
            if (Together == Rule.Part && sum > 100) return $"'{Name}' must add up to at most 100, not {sum}";
            return null;
        }
    }

    /// <summary>The keys of a table of people, in <c>people/*.toml</c> and a ruleset's <c>people</c> (docs/RULESETS.md "People").</summary>
    public static class PeopleKeys
    {
        /// <summary>Every key, in the order of the fields of <see cref="PeopleFigures"/>.</summary>
        public static readonly IReadOnlyList<PeopleKey> All = Make();

        static readonly Dictionary<string, PeopleKey> s_ByName = ByName();

        static PeopleKey[] Make()
        {
            var keys = new List<PeopleKey>();
            int next = PeopleFigures.First;
            void Add(string name, int length, int min, int max, PeopleKey.Rule together = PeopleKey.Rule.Any)
            {
                keys.Add(new PeopleKey(name, next, length, min, max, together));
                next += length;
            }

            Add("life_expectancy", 2, 300, 1000);
            Add("births", 7, 0, 500);
            Add("ages", 6, 0, 100, PeopleKey.Rule.Whole);
            Add("natural_change", 1, -500, 500);
            Add("household_kinds", 5, 0, 100, PeopleKey.Rule.Whole);
            Add("household_sizes", 4, 0, 100, PeopleKey.Rule.Whole);
            Add("household_size", 1, 100, 1500);
            Add("school_ages", 4, 3, 35, PeopleKey.Rule.Rising);
            Add("education_25_34", 3, 0, 100, PeopleKey.Rule.Part);
            Add("education_35_54", 3, 0, 100, PeopleKey.Rule.Part);
            Add("education_55_plus", 3, 0, 100, PeopleKey.Rule.Part);
            Add("leaving_home", 1, 150, 450);
            Add("retirement", 2, 400, 850);
            Add("religious", 1, 0, 100);
            Add("homes_lived_in", 1, 1, 100);
            Add("holidays", 4, 101, 1231, PeopleKey.Rule.Days);
            return keys.ToArray();
        }

        static Dictionary<string, PeopleKey> ByName()
        {
            var byName = new Dictionary<string, PeopleKey>(StringComparer.Ordinal);
            foreach (PeopleKey key in All) byName.Add(key.Name, key);
            return byName;
        }

        /// <summary>The key of a name, or null.</summary>
        public static PeopleKey Find(string name) => name != null && s_ByName.TryGetValue(name, out PeopleKey key) ? key : null;

        /// <summary>Whether a text is an ISO 3166 code as the tables write it: two capitals.</summary>
        public static bool IsCountry(string code) =>
            code != null && code.Length == 2 && code[0] >= 'A' && code[0] <= 'Z' && code[1] >= 'A' && code[1] <= 'Z';
    }
}
