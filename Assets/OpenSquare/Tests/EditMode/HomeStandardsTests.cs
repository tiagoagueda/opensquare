using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Services;
using OpenSquare.Core.Zoning;

namespace OpenSquare.Tests
{
    /// <summary>Homes that improve when their needs are met (issue #660): the ladder, the months it takes, what it is worth, and which services count. Unity-free.</summary>
    public class HomeStandardsTests
    {
        const HomeNeeds Utilities = HomeNeeds.Power | HomeNeeds.Water | HomeNeeds.Sewage;
        const HomeNeeds Everyday = Utilities | HomeNeeds.School | HomeNeeds.Healthcare;

        [Test]
        public void EveryNeedBelongsToOneLevel()
        {
            HomeNeeds all = HomeNeeds.None;
            for (int l = 1; l <= HomeStandards.Top; l++)
            {
                HomeNeeds needs = HomeStandards.NeedsOf((HomeLevel)l);
                Assert.That(needs, Is.Not.EqualTo(HomeNeeds.None));
                Assert.That(all & needs, Is.EqualTo(HomeNeeds.None), "level " + l + " repeats a need");
                all |= needs;
            }

            Assert.That(all, Is.EqualTo(HomeNeeds.All));
            foreach (HomeNeeds need in HomeStandards.Each(HomeNeeds.All)) Assert.That(HomeStandards.NameOf(need), Is.Not.Empty);
        }

        [Test]
        public void ALevelIsEarnedOnlyWithEveryLevelBelowIt()
        {
            Assert.That(HomeStandards.Earned(HomeNeeds.None), Is.EqualTo(HomeLevel.Bare));
            Assert.That(HomeStandards.Earned(Utilities), Is.EqualTo(HomeLevel.Basic));
            Assert.That(HomeStandards.Earned(Everyday), Is.EqualTo(HomeLevel.Everyday));
            Assert.That(HomeStandards.Earned(HomeNeeds.All), Is.EqualTo(HomeLevel.Fine));
            Assert.That(HomeStandards.Earned(HomeNeeds.All & ~HomeNeeds.School), Is.EqualTo(HomeLevel.Basic), "a park does not make up for a school");
            Assert.That(HomeStandards.Earned(HomeNeeds.All & ~HomeNeeds.Water), Is.EqualTo(HomeLevel.Bare));
        }

        [Test]
        public void HomesSayWhatTheyNeedNext()
        {
            Assert.That(HomeStandards.Missing(HomeLevel.Basic, Utilities), Is.EqualTo(HomeNeeds.School | HomeNeeds.Healthcare));
            Assert.That(HomeStandards.Missing(HomeLevel.Basic, Utilities | HomeNeeds.School), Is.EqualTo(HomeNeeds.Healthcare));
            Assert.That(HomeStandards.Missing(HomeLevel.Everyday, Everyday & ~HomeNeeds.Water), Is.EqualTo(HomeNeeds.Water), "what they are about to lose comes first");
            Assert.That(HomeStandards.Missing(HomeLevel.Basic, Everyday), Is.EqualTo(HomeNeeds.None), "earned: only time is wanting");
            Assert.That(HomeStandards.Missing(HomeLevel.Fine, HomeNeeds.All), Is.EqualTo(HomeNeeds.None));
        }

        [Test]
        public void HomesImproveOneStepAtATimeAfterMonthsOfEarningIt()
        {
            HomeStandardState s = HomeStandards.First(Utilities);
            Assert.That(s.Level, Is.EqualTo(HomeLevel.Basic), "first looked at: at once on the level earned");
            for (int m = 1; m < HomeStandards.MonthsToRise; m++)
            {
                s = HomeStandards.Step(s, HomeNeeds.All, false, 0f);
                Assert.That(s.Level, Is.EqualTo(HomeLevel.Basic), "month " + m);
            }

            HomeStandardState unlucky = HomeStandards.Step(s, HomeNeeds.All, false, 0.99f);
            Assert.That(unlucky.Level, Is.EqualTo(HomeLevel.Basic), "house by house");
            s = HomeStandards.Step(s, HomeNeeds.All, false, 0f);
            Assert.That(s.Level, Is.EqualTo(HomeLevel.Everyday), "one step, though all five are earned");
            Assert.That(s.MonthsEarned, Is.EqualTo(0));
            Assert.That(HomeStandards.Step(unlucky, HomeNeeds.All, false, 0f).Level, Is.EqualTo(HomeLevel.Everyday));
        }

        [Test]
        public void AShortOutageCostsNothingAndALongOneAStep()
        {
            var s = new HomeStandardState { Level = HomeLevel.Connected };
            HomeNeeds met = HomeNeeds.All & ~HomeNeeds.Transit;
            for (int m = 1; m < HomeStandards.MonthsToFall; m++) s = HomeStandards.Step(s, met, false, 0f);
            Assert.That(s.Level, Is.EqualTo(HomeLevel.Connected));
            Assert.That(HomeStandards.Step(s, HomeNeeds.All, false, 0.99f).MonthsMissing, Is.EqualTo(0), "back in time");
            s = HomeStandards.Step(s, met, false, 0f);
            Assert.That(s.Level, Is.EqualTo(HomeLevel.Everyday));
            for (int m = 0; m < 50; m++) s = HomeStandards.Step(s, met, false, 0f);
            Assert.That(s.Level, Is.EqualTo(HomeLevel.Everyday), "it stays on the level it still earns");
        }

        [Test]
        public void NeglectedHomesNeverImprove()
        {
            HomeStandardState s = HomeStandards.First(Utilities);
            for (int m = 0; m < 50; m++) s = HomeStandards.Step(s, HomeNeeds.All, true, 0f);
            Assert.That(s.Level, Is.EqualTo(HomeLevel.Basic));
        }

        [Test]
        public void BetterHomesPleaseMoreAndLetForALittleMore()
        {
            Assert.That(HomeStandards.HomeQuality(BuildingAgeing.Full, HomeLevel.Bare), Is.EqualTo(BuildingAgeing.HomeQuality(BuildingAgeing.Full)));
            Assert.That(HomeStandards.HomeQuality(BuildingAgeing.Full, HomeLevel.Fine), Is.EqualTo(80));
            Assert.That(HomeStandards.RentPermille(HomeLevel.Bare), Is.EqualTo(1000));
            Assert.That(HomeStandards.RentPermille(HomeLevel.Fine), Is.EqualTo(1050), "rents rise a little");
        }

        [Test]
        public void CleanAirIsWhereItDoesNoHarm()
        {
            Assert.That(HomeStandards.CleanAirUpTo, Is.EqualTo((float)AirPollution.HarmlessUpTo));
        }

        [Test]
        public void PlacesNearByAreFoundAcrossSquares()
        {
            var stops = new NearbyPlaces(400f);
            Assert.That(stops.Any(0f, 0f), Is.False);
            stops.Add(-10f, 5f);
            stops.Add(1000f, 1000f);
            Assert.That(stops.Any(380f, 5f), Is.True);
            Assert.That(stops.Any(395f, 5f), Is.False);
            Assert.That(stops.Any(1000f, 610f), Is.True);
            Assert.That(stops.Any(-10f, 410f), Is.False);
        }

        static ServiceRegistry Registry()
        {
            var r = new ServiceRegistry();
            r.Register(new ServiceCategory("education.primary", "Primary schools"));
            r.Register(new ServiceCategory("education.secondary", "Secondary schools"));
            r.Register(new ServiceCategory("parks", "Parks"));
            r.Register(new ServiceType
            {
                Id = "education.primary", CategoryId = "education.primary", Demand = ServiceDemand.PrimaryPupils, Capacity = 5,
                RangeMetres = 1000, Effects = { new ServiceEffect(ServiceEffects.School, 75) },
            });
            r.Register(new ServiceType
            {
                Id = "education.secondary", CategoryId = "education.secondary", Demand = ServiceDemand.SecondaryPupils, Capacity = 5,
                RangeMetres = 1000, Effects = { new ServiceEffect(ServiceEffects.School, 75) },
            });
            r.Register(new ServiceType { Id = "parks.small", CategoryId = "parks", Capacity = 1000, RangeMetres = 500, Effects = { new ServiceEffect(ServiceEffects.Leisure, 20) } });
            return r;
        }

        static ServicePoint Point(ServiceRegistry r, int id, string type, float x, int staffingBp = 10_000, bool open = true) =>
            new ServicePoint { Id = id, TypeKey = r.Find(type).Key, X = x, StaffingBp = staffingBp, Open = open };

        static ServiceSite Home(float x, int primary) => new ServiceSite
        {
            Key = ServiceSite.KeyOf(x, 0f), X = x, Households = 1, Residents = 2 + primary, Pupils = primary, PrimaryPupils = primary,
        };

        [Test]
        public void HomesWithoutChildrenAreNotToldTheyLackASchool()
        {
            ServiceRegistry r = Registry();
            var sites = new List<ServiceSite> { Home(100f, 0), Home(200f, 3) };
            ServiceCoverageMap map = ServiceCoverageMap.Assign(r, sites, new List<ServicePoint> { Point(r, 1, "education.primary", 0f) });
            Assert.That(map.ServedBy(100f, 0f, "education.primary"), Is.EqualTo(0), "no pupil, no place taken");
            var services = new HomeServices(map);
            Assert.That(services.At(100f, 0f), Is.EqualTo(HomeNeeds.School));
            Assert.That(services.At(200f, 0f), Is.EqualTo(HomeNeeds.School));
            Assert.That(services.At(5000f, 0f), Is.EqualTo(HomeNeeds.None));
        }

        [Test]
        public void AFullSchoolCountsOnlyForThoseWithAPlaceInIt()
        {
            ServiceRegistry r = Registry();
            var sites = new List<ServiceSite> { Home(100f, 5), Home(200f, 2) };
            ServiceCoverageMap map = ServiceCoverageMap.Assign(r, sites, new List<ServicePoint> { Point(r, 1, "education.primary", 0f) });
            var services = new HomeServices(map);
            Assert.That(services.At(100f, 0f), Is.EqualTo(HomeNeeds.School));
            Assert.That(services.At(200f, 0f), Is.EqualTo(HomeNeeds.None));

            // Another one is built during the month: it counts before the next assignment.
            services = new HomeServices(map.WithPoints(new List<ServicePoint> { Point(r, 1, "education.primary", 0f), Point(r, 2, "education.primary", 300f) }));
            Assert.That(services.At(200f, 0f), Is.EqualTo(HomeNeeds.School));
        }

        [Test]
        public void ClosedAndUnstaffedBuildingsDoNotCountAndEachKindMeetsItsOwnNeed()
        {
            ServiceRegistry r = Registry();
            var sites = new List<ServiceSite> { Home(100f, 1) };
            var points = new List<ServicePoint> { Point(r, 1, "education.primary", 0f, open: false), Point(r, 2, "education.secondary", 0f), Point(r, 3, "parks.small", 0f, staffingBp: 0) };
            Assert.That(new HomeServices(ServiceCoverageMap.Assign(r, sites, points)).At(100f, 0f), Is.EqualTo(HomeNeeds.HigherSchool));
            points[2] = Point(r, 3, "parks.small", 0f);
            Assert.That(new HomeServices(ServiceCoverageMap.Assign(r, sites, points)).At(100f, 0f), Is.EqualTo(HomeNeeds.HigherSchool | HomeNeeds.Park));
            Assert.That(new HomeServices(null).At(0f, 0f), Is.EqualTo(HomeNeeds.None));
        }

        [Test]
        public void TheNeedsAreListedInTheLaddersOrder()
        {
            Assert.That(HomeStandards.Each(HomeNeeds.Quiet | HomeNeeds.Power | HomeNeeds.Park).ToArray(), Is.EqualTo(new[] { HomeNeeds.Power, HomeNeeds.Park, HomeNeeds.Quiet }));
        }
    }
}
