using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;

namespace OpenSquare.Tests
{
    /// <summary>Firms whose building has gone (issue #1784): they stop, look for other premises and close after a month without any.</summary>
    public class LostPremisesTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        /// <summary>Two plots of offices that can be pulled down.</summary>
        sealed class Offices : IFirmSites, IPremisesRegister
        {
            public readonly SortedDictionary<int, FirmSite> Standing = new SortedDictionary<int, FirmSite>();
            public readonly Dictionary<int, int> Firm = new Dictionary<int, int>();
            public int Searches;

            public FirmSite Build(int id, int areaM2)
            {
                var site = new FirmSite { Id = id, Position = new MapPoint(id * 100, 0), FloorAreaM2 = areaM2, LandUse = "commercial", MonthlyRentCents = 100_00 };
                Standing[id] = site;
                return site;
            }

            public void PullDown(int id)
            {
                Standing.Remove(id);
                Firm.Remove(id);
            }

            public bool TryFindSite(string landUse, int pollutionClass, int minFloorAreaM2, string resource, MapPoint near, out FirmSite site)
            {
                Searches++;
                foreach (FirmSite s in Standing.Values)
                {
                    if (Firm.ContainsKey(s.Id) || s.LandUse != landUse || s.FloorAreaM2 < minFloorAreaM2) continue;
                    site = s;
                    return true;
                }

                site = default;
                return false;
            }

            public bool TryGetSite(int siteId, out FirmSite site) => Standing.TryGetValue(siteId, out site);
            public void Occupy(int siteId, int firmId) => Firm[siteId] = firmId;
            public void Vacate(int siteId) => Firm.Remove(siteId);
            public void GetSiteIds(HashSet<int> into) => into.UnionWith(Standing.Keys);
        }

        static GoodsCatalog Catalog(int areaPerWorker = 25)
        {
            var c = new GoodsCatalog();
            c.Add(new GoodDef { Id = "advice", Sector = GoodSector.Service, Cargo = CargoClass.None, Unit = "h", WorldPriceCents = 60_00 });
            var office = new IndustryDef { Id = "office", Kind = IndustryKind.Office, LandUse = "commercial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, MinWorkers = 1, StartWorkers = 4, MaxWorkers = 8, FloorAreaPerWorkerM2 = areaPerWorker };
            office.Outputs.Add(new GoodRate(0, 3500));
            c.Add(office);
            return c;
        }

        static (EconomyWorld w, Offices sites, Firm firm) Town(int areaPerWorker = 25)
        {
            var sites = new Offices();
            var services = new EconomyServices { Households = new SyntheticHouseholds(40, new MapPoint(0, 0), 500, 5), Sites = sites };
            var w = new EconomyWorld(Catalog(areaPerWorker), new FixedFiscalRules(), services, 5, Start);
            Firm firm = w.Found(w.Catalog.Industry("office"), sites.Build(1, 4 * areaPerWorker));
            Hours(w, 48);
            Assert.That(firm.Workers, Is.EqualTo(4), "staffed before anything happens");
            Assert.That(firm.WorkPermille, Is.EqualTo(FirmOutages.Full));
            return (w, sites, firm);
        }

        static void Hours(EconomyWorld w, int hours)
        {
            long now = w.NowMs;
            for (int h = 0; h < hours; h++) w.Step(now += EconomyMath.MsPerHour);
        }

        [Test]
        public void AFirmMovesToOtherPremisesTheMorningAfter()
        {
            (EconomyWorld w, Offices sites, Firm firm) = Town();
            long cash = firm.Cash;
            sites.PullDown(1);
            sites.Build(2, 100);
            Hours(w, 24);
            Assert.That(firm.SiteId, Is.EqualTo(2));
            Assert.That(sites.Firm[2], Is.EqualTo(firm.Id));
            Assert.That(firm.Position, Is.EqualTo(new MapPoint(200, 0)));
            Assert.That(firm.Workers, Is.EqualTo(4), "its staff come along");
            Assert.That(firm.WorkPermille, Is.EqualTo(FirmOutages.Full));
            Assert.That(firm.Cash, Is.LessThan(cash), "the move costs, and nobody compensates it");
            Assert.That(w.DrainEvents().Any(e => e.Title.Contains("lost its premises and moves")));
        }

        /// <summary>A quarry's or a farm's site is thousands of square metres for a few workers: moving by the square metre would bankrupt it.</summary>
        [Test]
        public void AForcedMoveDoesNotBankruptAFirmWithALargeSite()
        {
            (EconomyWorld w, Offices sites, Firm firm) = Town(1_000);
            long cash = firm.Cash, wages = firm.Employees.Sum(e => e.MonthlyWageCents);
            sites.PullDown(1);
            sites.Build(2, 4_000);
            Hours(w, 24);
            Assert.That(firm.SiteId, Is.EqualTo(2));
            Assert.That(cash - firm.Cash, Is.EqualTo(wages), "a month's wages, not 200,000 for the square metres");
            Hours(w, 24 * 60);
            Assert.That(firm.State, Is.EqualTo(FirmState.Active), "two month ends later it is still in business");
        }

        [Test]
        public void AForcedMoveTakesNoMoreThanTheFirmHas()
        {
            (EconomyWorld w, Offices sites, Firm firm) = Town();
            firm.Cash = 10_00;
            sites.PullDown(1);
            sites.Build(2, 100);
            Hours(w, 24);
            Assert.That(firm.SiteId, Is.EqualTo(2));
            Assert.That(firm.Cash, Is.GreaterThanOrEqualTo(0));
        }

        [Test]
        public void TheMonthOfLookingIsCountedFromTheLoss()
        {
            (EconomyWorld w, Offices sites, Firm firm) = Town();
            Hours(w, 24 * 27); // to 30 January
            sites.PullDown(1);
            Hours(w, 24);
            Assert.That(firm.HasPremises, Is.False);
            firm.ThisMonth = default; // it had sold nothing yet
            Hours(w, 24 * 2);
            Assert.That(GameCalendar.ToDate(w.NowMs).Month, Is.EqualTo(2));
            Assert.That(firm.State, Is.EqualTo(FirmState.Active), "two days of looking are not a month");
            Hours(w, 24 * 26);
            Assert.That(firm.State, Is.EqualTo(FirmState.Active));
            Hours(w, 24 * 3);
            Assert.That(firm.State, Is.EqualTo(FirmState.Closed), "nothing found in all of February");
        }

        [Test]
        public void AHopelessSearchIsNotRepeatedForEachFirm()
        {
            (EconomyWorld w, Offices sites, Firm firm) = Town();
            Firm second = w.Found(w.Catalog.Industry("office"), sites.Build(3, 100));
            sites.PullDown(1);
            sites.PullDown(3);
            Hours(w, 24);
            Assert.That(firm.HasPremises || second.HasPremises, Is.False);
            sites.Searches = 0;
            Hours(w, 24);
            Assert.That(sites.Searches, Is.EqualTo(2), "once for all its workers and once for the fewest, whoever asks");
            sites.Build(4, 100);
            Hours(w, 24);
            Assert.That(firm.SiteId, Is.EqualTo(4), "every morning afresh");
            Assert.That(second.HasPremises, Is.False);
        }

        [Test]
        public void SmallerPremisesAreBetterThanNone()
        {
            (EconomyWorld w, Offices sites, Firm firm) = Town();
            sites.PullDown(1);
            sites.Build(2, 50);
            Hours(w, 24);
            Assert.That(firm.SiteId, Is.EqualTo(2));
            Assert.That((firm.Workers, firm.TargetWorkers), Is.EqualTo((2, 2)), "only two fit");
        }

        [Test]
        public void WithoutPremisesItStandsStillAndClosesWithItsOwnReason()
        {
            (EconomyWorld w, Offices sites, Firm firm) = Town();
            int looking = Seekers((SyntheticHouseholds)w.Services.Households);
            sites.PullDown(1);
            Hours(w, 24);
            Assert.That(firm.HasPremises, Is.False);
            Assert.That(firm.WorkPermille, Is.Zero, "nothing made, sold or served");
            Assert.That(firm.IsOpenAt(w.NowMs), Is.False);
            Assert.That(firm.State, Is.EqualTo(FirmState.Active), "it is still looking");
            Assert.That(w.FirmsShut, Is.Zero, "no outage");
            Assert.That(w.FirmsInNeed().Select(n => n.Kind), Is.EqualTo(new[] { FirmNeedKind.Premises }));

            Hours(w, 24 * 62);
            Assert.That(firm.State, Is.EqualTo(FirmState.Closed));
            Assert.That(firm.Workers, Is.Zero);
            Assert.That(Seekers((SyntheticHouseholds)w.Services.Households), Is.EqualTo(looking + 4), "its staff look for work");
            Assert.That(w.Closures.Single(c => c.FirmId == firm.Id).Reason, Is.EqualTo(ClosureReason.LostPremises));
            Assert.That(w.DrainEvents().Any(e => e.Title.Contains("it lost its premises")));
        }

        static int Seekers(SyntheticHouseholds people)
        {
            var list = new List<JobSeeker>();
            people.GetJobSeekers(list);
            return list.Count;
        }

        [Test]
        public void ASavedFirmWithoutABuildingLooksForOneAfterLoading()
        {
            (EconomyWorld w, Offices sites, Firm firm) = Town();
            sites.PullDown(1); // saved before the economy noticed, as in every older save

            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) w.Write(writer);
            stream.Position = 0;
            var loaded = new EconomyWorld(Catalog(), new FixedFiscalRules(), new EconomyServices(), w.Seed, 0);
            using (var reader = new BinaryReader(stream)) loaded.Read(reader);
            loaded.Services.Sites = sites;
            Hours(loaded, 24);
            Assert.That(loaded.Firms[firm.Id].HasPremises, Is.False);
            sites.Build(3, 100);
            Hours(loaded, 24);
            Assert.That(loaded.Firms[firm.Id].SiteId, Is.EqualTo(3));
        }

        [Test]
        public void StandInSitesLoseNobody()
        {
            var services = new EconomyServices { Households = new SyntheticHouseholds(40, new MapPoint(0, 0), 500, 5), Sites = new VirtualSites() };
            var w = new EconomyWorld(Catalog(), new FixedFiscalRules(), services, 5, Start);
            Firm firm = w.Found(w.Catalog.Industry("office"), new FirmSite { Id = 99, LandUse = "commercial", FloorAreaM2 = 100 });
            Hours(w, 48);
            Assert.That(firm.SiteId, Is.EqualTo(99));
        }
    }
}
