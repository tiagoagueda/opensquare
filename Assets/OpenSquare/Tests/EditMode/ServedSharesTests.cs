using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Services;

namespace OpenSquare.Tests
{
    /// <summary>The served-share statistics challenges and scenarios read (issue #651).</summary>
    public class ServedSharesTests
    {
        static ServiceRegistry Registry()
        {
            var r = new ServiceRegistry();
            r.Register(new ServiceCategory("health", "Healthcare"));
            r.Register(new ServiceCategory("education.primary", "Primary schools"));
            r.Register(new ServiceType { Id = "health.clinic", CategoryId = "health", Capacity = 100, RangeMetres = 500 });
            r.Register(new ServiceType { Id = "education.primary", CategoryId = "education.primary", Demand = ServiceDemand.PrimaryPupils, Capacity = 4, RangeMetres = 500 });
            return r;
        }

        static ServicePoint Point(ServiceRegistry r, int id, string type, float x) =>
            new ServicePoint { Id = id, TypeKey = r.Find(type).Key, X = x, Z = 0f, StaffingBp = 10_000, Open = true };

        static ServiceSite Home(float x, int residents, int primary = 0) => new ServiceSite
        {
            Key = ServiceSite.KeyOf(x, 0f), X = x, Households = 1, Residents = residents, Pupils = primary, PrimaryPupils = primary,
        };

        [Test]
        public void TheShareCountsTheCategorysClientsNotHouseholds()
        {
            ServiceRegistry r = Registry();
            var sites = new List<ServiceSite> { Home(100f, 9), Home(2000f, 1) };
            ServiceCoverageMap map = ServiceCoverageMap.Assign(r, sites, new List<ServicePoint> { Point(r, 1, "health.clinic", 0f) });

            Assert.That(ServedShares.ShareBp(map, sites, "health"), Is.EqualTo(9_000), "9 of the 10 residents live within the clinic's reach");
        }

        [Test]
        public void APupilWithoutAPlaceIsNotServed()
        {
            ServiceRegistry r = Registry();
            // The school takes 4 pupils: the nearer home's 3 fit, the farther home's 3 do not.
            var sites = new List<ServiceSite> { Home(100f, 5, 3), Home(200f, 5, 3), Home(300f, 4) };
            ServiceCoverageMap map = ServiceCoverageMap.Assign(r, sites, new List<ServicePoint> { Point(r, 1, "education.primary", 0f) });

            Assert.That(ServedShares.ShareBp(map, sites, "education.primary"), Is.EqualTo(5_000));
        }

        [Test]
        public void NobodyToServeOrNoSuchCategoryIsNothingServed()
        {
            ServiceRegistry r = Registry();
            var sites = new List<ServiceSite> { Home(100f, 5) };
            ServiceCoverageMap map = ServiceCoverageMap.Assign(r, sites, new List<ServicePoint> { Point(r, 1, "education.primary", 0f) });

            Assert.That(ServedShares.ShareBp(map, sites, "education.primary"), Is.EqualTo(0), "no pupils: an empty town meets no goal");
            Assert.That(ServedShares.ShareBp(map, sites, "fire"), Is.EqualTo(0), "no fire service in these packages");
            Assert.That(ServedShares.ShareBp(null, sites, "health"), Is.EqualTo(0));
        }

        [Test]
        public void EveryStatisticNamesACategory()
        {
            var seen = new HashSet<string>();
            foreach ((string stat, string category) in ServedShares.Stats)
            {
                Assert.That(stat, Does.StartWith("served_"));
                Assert.That(string.IsNullOrEmpty(category), Is.False);
                Assert.That(seen.Add(stat), Is.True, stat + " twice");
            }
        }
    }
}
