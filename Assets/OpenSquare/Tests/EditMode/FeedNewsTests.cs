using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.People;

namespace OpenSquare.Tests
{
    /// <summary>Life events (issue #759) and rare surprises (issue #789) in the feed.</summary>
    public class FeedNewsTests
    {
        const uint Seed = 12345;

        static LifeNewsItem Item(LifeNewsKind kind, long day, ulong key) => new LifeNewsItem { Kind = kind, Day = day, Key = key, People = 3 };

        static List<(long day, LifeNewsItem item)> Run(int days, int perDay)
        {
            var teller = new LifeNewsTeller();
            var told = new List<(long, LifeNewsItem)>();
            for (long day = 0; day < days; day++)
            {
                for (int i = 0; i < perDay; i++)
                {
                    teller.Offer(Item((LifeNewsKind)(i % 3), day, (ulong)(day * 1000 + i)), Seed);
                }

                if (teller.TryTell(Seed, day, out LifeNewsItem item)) told.Add((day, item));
            }

            return told;
        }

        [Test]
        public void ABigCityHearsAboutOneLineAWeek()
        {
            var told = Run(700, 300);
            Assert.That(told.Count, Is.InRange(700 / LifeNewsTeller.MaxGapDays, 700 / LifeNewsTeller.MinGapDays + 1));
            for (int i = 1; i < told.Count; i++)
            {
                Assert.That(told[i].day - told[i - 1].day, Is.InRange(LifeNewsTeller.MinGapDays, LifeNewsTeller.MaxGapDays));
                Assert.That(told[i].item.Kind, Is.Not.EqualTo(told[i - 1].item.Kind), "the kinds take turns");
            }
        }

        [Test]
        public void TheSameEventsGiveTheSameLines()
        {
            var a = Run(100, 20);
            var b = Run(100, 20);
            Assert.That(b.Count, Is.EqualTo(a.Count));
            for (int i = 0; i < a.Count; i++) Assert.That(b[i].item.Key, Is.EqualTo(a[i].item.Key));
        }

        [Test]
        public void ALineIsToldOnceAndOldNewsNever()
        {
            var teller = new LifeNewsTeller();
            teller.Offer(Item(LifeNewsKind.MovedIn, 10, 1), Seed);
            Assert.That(teller.TryTell(Seed, 10, out _), Is.True);
            Assert.That(teller.TryTell(Seed, 40, out _), Is.False, "told already");

            teller.Offer(Item(LifeNewsKind.Graduated, 50, 2), Seed);
            Assert.That(teller.TryTell(Seed, 50 + LifeNewsTeller.KeepDays + 1, out _), Is.False);
        }

        [Test]
        public void AnotherGameStartsAfresh()
        {
            var teller = new LifeNewsTeller();
            teller.Offer(Item(LifeNewsKind.MovedIn, 500, 1), Seed);
            Assert.That(teller.TryTell(Seed, 500, out _), Is.True);
            Assert.That(teller.TryTell(Seed, 3, out _), Is.False, "the earlier game's events are forgotten");
            teller.Offer(Item(LifeNewsKind.MovedIn, 4, 2), Seed);
            Assert.That(teller.TryTell(Seed, 4, out _), Is.True);
        }

        [Test]
        public void TheLinesNameWhatHappened()
        {
            Assert.That(Item(LifeNewsKind.MovedIn, 0, 1).Title().ToString(), Does.Contain("3"));
            var firm = new LifeNewsItem { Kind = LifeNewsKind.FirmOpened, Industry = "Bakery" };
            Assert.That(firm.Title().ToString(), Does.Contain("Bakery"));
            var school = new LifeNewsItem { Kind = LifeNewsKind.Graduated };
            var degree = new LifeNewsItem { Kind = LifeNewsKind.Graduated, University = true };
            Assert.That(school.Title().ToString(), Is.Not.EqualTo(degree.Title().ToString()));
        }

        [Test]
        public void ThePlayerCanTurnThemOff()
        {
            var before = LifeNews.Wanted;
            try
            {
                LifeNews.Wanted = null;
                Assert.That(LifeNews.IsWanted, Is.True);
                LifeNews.Wanted = () => false;
                Assert.That(LifeNews.IsWanted, Is.False);
            }
            finally
            {
                LifeNews.Wanted = before;
            }
        }

        static SurpriseSite Inland(double latitude) => new SurpriseSite { Latitude = latitude };

        static List<Surprise> Years(uint seed, SurpriseSite site, int years)
        {
            var list = new List<Surprise>();
            for (long day = 0; day < years * 12 * RareSurprises.BlockDays; day += RareSurprises.BlockDays)
            {
                list.Add(RareSurprises.OfBlock(seed, day, site));
            }

            return list;
        }

        [Test]
        public void ASurpriseAboutOnceAMonthOneAtATime()
        {
            SurpriseSite site = Inland(40);
            var list = Years(Seed, site, 10);
            for (int i = 0; i < list.Count; i++)
            {
                Surprise s = list[i];
                Assert.That(s.Kind, Is.Not.Null);
                Assert.That(s.Kind.Days, Is.InRange(1, RareSurprises.LongestDays));
                Assert.That(s.EndDay, Is.LessThanOrEqualTo((i + 1) * RareSurprises.BlockDays));
                for (long day = s.StartDay; day < s.EndDay; day++)
                {
                    Assert.That(RareSurprises.TryOn(Seed, day, site, out Surprise on), Is.True);
                    Assert.That(on.StartDay, Is.EqualTo(s.StartDay));
                }

                Assert.That(RareSurprises.TryOn(Seed, s.EndDay, site, out _) && RareSurprises.OfBlock(Seed, s.EndDay, site).StartDay == s.StartDay, Is.False);
                Assert.That(RareSurprises.TryEnded(Seed, s.EndDay, site, out Surprise ended), Is.True);
                Assert.That(ended.Kind, Is.SameAs(s.Kind));
                Assert.That(RareSurprises.Next(Seed, s.StartDay, site).StartDay, Is.EqualTo(s.StartDay));
                Assert.That(RareSurprises.Next(Seed, s.StartDay + 1, site).StartDay, Is.GreaterThan(s.StartDay));
            }
        }

        [Test]
        public void SurprisesVary()
        {
            var kinds = new HashSet<string>();
            foreach (Surprise s in Years(Seed, new SurpriseSite { Latitude = 60, Sea = true }, 20)) kinds.Add(s.Kind.Id);
            Assert.That(kinds.Count, Is.EqualTo(RareSurprises.All.Count));
        }

        [Test]
        public void NoShipsInlandNoPolarLightsInTheTropicsAndSeasonsFlip()
        {
            foreach (Surprise s in Years(Seed, Inland(5), 20))
            {
                Assert.That(s.Kind.Id, Is.Not.EqualTo("tallships"));
                Assert.That(s.Kind.Id, Is.Not.EqualTo("aurora"));
            }

            SurpriseKind balloons = RareSurprises.Find("balloons");
            long july = GameCalendar.DayNumber(GameCalendar.ToMilliseconds(2026, 7, 10));
            long january = GameCalendar.DayNumber(GameCalendar.ToMilliseconds(2026, 1, 10));
            Assert.That(RareSurprises.Fits(balloons, july, Inland(40)), Is.True);
            Assert.That(RareSurprises.Fits(balloons, january, Inland(40)), Is.False);
            Assert.That(RareSurprises.Fits(balloons, january, Inland(-35)), Is.True);
            Assert.That(RareSurprises.Fits(balloons, july, Inland(-35)), Is.False);
        }

        [Test]
        public void VisitorsComeWhileItLastsToATownBigEnough()
        {
            SurpriseSite site = Inland(40);
            Surprise s = RareSurprises.OfBlock(Seed, 0, site);
            Assert.That(RareSurprises.BumpPermille(Seed, s.StartDay, site, RareSurprises.MinResidents), Is.EqualTo(s.Kind.BumpPermille));
            Assert.That(RareSurprises.BumpPermille(Seed, s.StartDay, site, RareSurprises.MinResidents - 1), Is.Zero);
            Assert.That(RareSurprises.BumpPermille(Seed, s.EndDay, site, 10_000), Is.Zero);
        }

        [Test]
        public void EveryKindIsComplete()
        {
            var ids = new HashSet<string>();
            foreach (SurpriseKind k in RareSurprises.All)
            {
                Assert.That(ids.Add(k.Id), Is.True, k.Id);
                Assert.That(k.Title, Is.Not.Empty);
                Assert.That(k.Body, Is.Not.Empty);
                Assert.That(k.Days > 1, Is.EqualTo(k.EndTitle != null), k.Id);
                Assert.That(k.BumpPermille, Is.InRange(1, 60), k.Id);
            }
        }
    }
}
