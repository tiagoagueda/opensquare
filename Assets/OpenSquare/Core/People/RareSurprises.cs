using System;
using System.Collections.Generic;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.People
{
    /// <summary>One kind of rare surprise (issue #789).</summary>
    public sealed class SurpriseKind
    {
        /// <summary>For the console.</summary>
        public string Id;

        /// <summary>The line when it starts and, for one of more than a day, when it is over (English, translated when shown).</summary>
        public string Title, EndTitle;

        /// <summary>The start line's text.</summary>
        public string Body;

        /// <summary>Days it lasts, 1 to <see cref="RareSurprises.LongestDays"/>.</summary>
        public int Days;

        /// <summary>The months it may start in, bit 0 January, as in the northern hemisphere.</summary>
        public int Months = RareSurprises.AllYear;

        /// <summary>Only this far or further from the equator, degrees.</summary>
        public double MinLatitude;

        /// <summary>Only on a map with the sea.</summary>
        public bool NeedsSea;

        /// <summary>Whether it happens at a spot in town the camera can go to.</summary>
        public bool HasPlace;

        /// <summary>Thousandths more leisure visitors while it lasts.</summary>
        public int BumpPermille;
    }

    /// <summary>What a map offers a surprise.</summary>
    public struct SurpriseSite
    {
        public double Latitude;
        public bool Sea;
    }

    /// <summary>A surprise and the calendar day it starts.</summary>
    public struct Surprise
    {
        public SurpriseKind Kind;
        public long StartDay;

        /// <summary>The first day after it.</summary>
        public long EndDay => StartDay + Kind.Days;
    }

    /// <summary>
    /// The city's rare surprises (issue #789, docs/PEOPLE.md): a film crew, a
    /// balloon festival. Unplanned and free: one in every block of
    /// <see cref="BlockDays"/> days, on a day, of a kind and for as long as the
    /// world seed and the block say, so nothing is saved and every machine of a
    /// shared game agrees. They close no road and ask for no service (dated
    /// events are the calendar's, issue #761); while one lasts a few more
    /// visitors come. Unity-free.
    /// </summary>
    public static class RareSurprises
    {
        /// <summary>A month of the calendar: one surprise in each.</summary>
        public const int BlockDays = 30;

        public const int LongestDays = 5;

        /// <summary>A place smaller than this has no surprises.</summary>
        public const int MinResidents = 200;

        public const int AllYear = 0xFFF;

        /// <summary>May to September; April to October; spring and autumn; September to March.</summary>
        const int Summer = 0x1F0, Warm = 0x3F8, Passage = 0x71C, DarkNights = 0xF07;

        static readonly SurpriseKind[] s_All =
        {
            new SurpriseKind
            {
                Id = "film", Days = 3, HasPlace = true, BumpPermille = 20,
                Title = Translations.Mark("A film crew is shooting in town"),
                Body = Translations.Mark("Lights, vans and curious onlookers."),
                EndTitle = Translations.Mark("The film crew has packed up"),
            },
            new SurpriseKind
            {
                Id = "balloons", Days = 3, HasPlace = true, BumpPermille = 60, Months = Summer,
                Title = Translations.Mark("A balloon festival fills the sky"),
                Body = Translations.Mark("Balloons of every colour drift over the roofs."),
                EndTitle = Translations.Mark("The last balloons have landed"),
            },
            new SurpriseKind
            {
                Id = "mural", Days = 4, HasPlace = true, BumpPermille = 20,
                Title = Translations.Mark("A giant mural is being painted"),
                Body = Translations.Mark("A blank wall is turning into a picture."),
                EndTitle = Translations.Mark("The new mural is finished"),
            },
            new SurpriseKind
            {
                Id = "dancers", Days = 1, HasPlace = true, BumpPermille = 10,
                Title = Translations.Mark("Dancers have taken over a square"),
                Body = Translations.Mark("Nobody saw it coming, and everybody is filming."),
            },
            new SurpriseKind
            {
                Id = "circus", Days = 5, HasPlace = true, BumpPermille = 40, Months = Warm,
                Title = Translations.Mark("A travelling circus has pitched its tent"),
                Body = Translations.Mark("Jugglers and acrobats are in town for a few days."),
                EndTitle = Translations.Mark("The circus has moved on"),
            },
            new SurpriseKind
            {
                Id = "birds", Days = 4, HasPlace = true, BumpPermille = 20, Months = Passage,
                Title = Translations.Mark("Rare birds have stopped over"),
                Body = Translations.Mark("Birdwatchers are out with their binoculars."),
                EndTitle = Translations.Mark("The rare birds have flown on"),
            },
            new SurpriseKind
            {
                Id = "tallships", Days = 3, NeedsSea = true, BumpPermille = 50, Months = Summer,
                Title = Translations.Mark("Tall ships are visiting the coast"),
                Body = Translations.Mark("Masts and sails along the waterfront."),
                EndTitle = Translations.Mark("The tall ships have sailed"),
            },
            new SurpriseKind
            {
                Id = "aurora", Days = 2, MinLatitude = 55, BumpPermille = 40, Months = DarkNights,
                Title = Translations.Mark("Polar lights over the city"),
                Body = Translations.Mark("Green curtains of light in the night sky."),
                EndTitle = Translations.Mark("The polar lights have faded"),
            },
            new SurpriseKind
            {
                Id = "meteors", Days = 1, BumpPermille = 10,
                Title = Translations.Mark("A meteor shower lights up the night"),
                Body = Translations.Mark("People are out looking up."),
            },
        };

        public static IReadOnlyList<SurpriseKind> All => s_All;

        public static SurpriseKind Find(string id)
        {
            foreach (SurpriseKind k in s_All)
            {
                if (string.Equals(k.Id, id, StringComparison.OrdinalIgnoreCase)) return k;
            }

            return null;
        }

        /// <summary>Whether this map can have the kind, started on <paramref name="day"/>.</summary>
        public static bool Fits(SurpriseKind kind, long day, in SurpriseSite site)
        {
            if (kind.NeedsSea && !site.Sea) return false;
            if (Math.Abs(site.Latitude) < kind.MinLatitude) return false;
            GameCalendar.CivilFromDays((int)day, out _, out int month, out _);
            int index = month - 1;
            if (site.Latitude < 0) index = (index + 6) % 12; // the southern hemisphere's seasons
            return (kind.Months & (1 << index)) != 0;
        }

        /// <summary>The surprise of the block of days <paramref name="day"/> is in, whether it is on yet or not.</summary>
        public static Surprise OfBlock(uint worldSeed, long day, in SurpriseSite site)
        {
            long block = day >= 0 ? day / BlockDays : (day - BlockDays + 1) / BlockDays;
            long start = block * BlockDays + NewsDraw.Of(worldSeed, block, 2) % (BlockDays - LongestDays + 1);
            int fitting = 0;
            foreach (SurpriseKind k in s_All)
            {
                if (Fits(k, start, site)) fitting++;
            }

            // Some kinds fit every map all year, so there is always one.
            int pick = (int)(NewsDraw.Of(worldSeed, block, 3) % (uint)fitting);
            foreach (SurpriseKind k in s_All)
            {
                if (Fits(k, start, site) && pick-- == 0) return new Surprise { Kind = k, StartDay = start };
            }

            return default;
        }

        /// <summary>The surprise going on on <paramref name="day"/>, if any.</summary>
        public static bool TryOn(uint worldSeed, long day, in SurpriseSite site, out Surprise surprise)
        {
            surprise = OfBlock(worldSeed, day, site);
            return day >= surprise.StartDay && day < surprise.EndDay;
        }

        /// <summary>The surprise that was on yesterday and is over on <paramref name="day"/>, if any.</summary>
        public static bool TryEnded(uint worldSeed, long day, in SurpriseSite site, out Surprise surprise) =>
            TryOn(worldSeed, day - 1, site, out surprise) && surprise.EndDay == day;

        /// <summary>The next surprise to start on or after <paramref name="day"/>.</summary>
        public static Surprise Next(uint worldSeed, long day, in SurpriseSite site)
        {
            Surprise s = OfBlock(worldSeed, day, site);
            return s.StartDay >= day ? s : OfBlock(worldSeed, day + BlockDays, site);
        }

        /// <summary>Thousandths more leisure visitors on <paramref name="day"/>.</summary>
        public static int BumpPermille(uint worldSeed, long day, in SurpriseSite site, int residents) =>
            residents >= MinResidents && TryOn(worldSeed, day, site, out Surprise s) ? s.Kind.BumpPermille : 0;
    }
}
