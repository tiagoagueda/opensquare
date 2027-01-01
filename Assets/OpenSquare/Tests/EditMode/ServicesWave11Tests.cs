using NUnit.Framework;
using OpenSquare.Core.Services;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>Service helicopters' cards (#744), the health service's figures (#742) and extending service buildings (#740).</summary>
    public class ServicesWave11Tests
    {
        static ServiceType Clinic() => new ServiceType
        {
            Id = "health.clinic", CategoryId = "health", Capacity = 8000, Staff = 20, Beds = 10, UpkeepCentsPerMonth = 100_000, BuildCostCents = 1_000_000,
            Demand = ServiceDemand.Residents, RangeMetres = 1500,
        };

        static ServiceRegistry RegistryWith(ServiceType t)
        {
            var r = new ServiceRegistry();
            r.Register(new ServiceCategory("health", "Healthcare"));
            r.Register(t);
            return r;
        }

        [Test]
        public void ARayMeetsAHelicopterWhereItIsAndMissesAround()
        {
            // Straight down on a helicopter at (100, 50, 200) facing north.
            float t = ServiceFlightPick.Hit(100, 100, 200, 0, -1, 0, 100, 50, 200, 0f);
            Assert.That(t, Is.EqualTo(100f - 50f - ServiceFlightPick.Height).Within(0.01f), "it hits the top of the box");
            Assert.That(ServiceFlightPick.Hit(130, 100, 200, 0, -1, 0, 100, 50, 200, 0f), Is.EqualTo(InspectMaths.Miss), "30 m to the side misses");
            // The box is longer than wide: 5 m along its heading is a hit facing north, a miss facing east.
            Assert.That(ServiceFlightPick.Hit(100, 100, 205, 0, -1, 0, 100, 50, 200, 0f), Is.Not.EqualTo(InspectMaths.Miss));
            Assert.That(ServiceFlightPick.Hit(100, 100, 205, 0, -1, 0, 100, 50, 200, (float)System.Math.PI / 2), Is.EqualTo(InspectMaths.Miss));
        }

        [Test]
        public void ExtensionsAddHalfTheTypesRoomEach()
        {
            ServiceType clinic = Clinic();
            Assert.That(ServiceGrowth.Of(clinic, 0), Is.SameAs(clinic));
            ServiceType one = ServiceGrowth.Of(clinic, 1);
            Assert.That(one.Capacity, Is.EqualTo(12_000));
            Assert.That(one.Staff, Is.EqualTo(30));
            Assert.That(one.Beds, Is.EqualTo(15));
            Assert.That(one.UpkeepCentsPerMonth, Is.EqualTo(150_000));
            Assert.That(one.Key, Is.EqualTo(clinic.Key), "still the same type");
            Assert.That(clinic.Capacity, Is.EqualTo(8000), "the type itself is not changed");
            Assert.That(ServiceGrowth.Of(clinic, 99).Capacity, Is.EqualTo(ServiceGrowth.Of(clinic, ServiceGrowth.MaxWings).Capacity), "never past the most");
        }

        [Test]
        public void AnExtensionIsCheaperThanANewBuildingAndRefusalsGiveReasons()
        {
            ServiceType clinic = Clinic();
            Assert.That(ServiceGrowth.CostCents(clinic), Is.EqualTo(400_000));
            Assert.That(ServiceGrowth.Refusal(clinic, 0), Is.Null);
            Assert.That(ServiceGrowth.Refusal(clinic, ServiceGrowth.MaxWings), Does.Contain("as big as it gets"));
            ServiceType landfill = Clinic();
            landfill.Demand = ServiceDemand.Waste;
            Assert.That(ServiceGrowth.Refusal(landfill, 0), Does.Contain("cannot be extended"));
            Assert.That(ServiceGrowth.Refusal(null, 0), Is.Not.Null);
        }

        [Test]
        public void AnExtendedBuildingServesMoreHomes()
        {
            ServiceType clinic = Clinic();
            clinic.Capacity = 100;
            ServiceRegistry r = RegistryWith(clinic);
            ServiceSite Site(float x, int residents) => new ServiceSite { Key = ServiceSite.KeyOf(x, 0), X = x, Z = 0, Residents = residents, Households = 1 };
            var sites = new[] { Site(100, 100), Site(200, 100) };
            var plain = new[] { new ServicePoint { Id = 1, TypeKey = clinic.Key, StaffingBp = 10_000, Open = true } };
            Assert.That(ServiceCoverageMap.Assign(r, sites, plain).Load(1), Is.EqualTo(100), "room for one site");
            var extended = new[] { new ServicePoint { Id = 1, TypeKey = clinic.Key, StaffingBp = 10_000, Open = true, Wings = 2 } };
            Assert.That(ServiceCoverageMap.Assign(r, sites, extended).Load(1), Is.EqualTo(200), "two wings make room for both");
        }

        [Test]
        public void ExtensionsRaiseTheMonthlyUpkeepAndBeds()
        {
            ServiceType clinic = Clinic();
            ServiceRegistry r = RegistryWith(clinic);
            long Month(int wings) => ServiceUpkeep.MonthlyByCategory(r, new[] { new ServicePoint { Id = 1, TypeKey = clinic.Key, Open = true, Wings = wings } })[0].cents;
            Assert.That(Month(0), Is.EqualTo(100_000));
            Assert.That(Month(2), Is.EqualTo(200_000));
            Assert.That(HealthRules.BedsOf(ServiceGrowth.Of(clinic, 2), 10_000, true), Is.EqualTo(20));
        }

        [Test]
        public void ABedLineSaysHowFullTheHospitalIs()
        {
            var care = new HealthCare { Today = 10 };
            care.SetHospitals(new[] { new HospitalBeds { Id = 7, Beds = 10, Background = 4 } });
            HealthFacts.BedFigures f = HealthFacts.BedsOf(care, 7);
            Assert.That((f.Beds, f.Occupied, f.Free), Is.EqualTo((10, 4, 6)));
            Assert.That(HealthFacts.BedsTone(f), Is.EqualTo(FactTone.Good));
            care.SetHospitals(new[] { new HospitalBeds { Id = 7, Beds = 10, Background = 9 } });
            Assert.That(HealthFacts.BedsTone(HealthFacts.BedsOf(care, 7)), Is.EqualTo(FactTone.Warning));
            care.SetHospitals(new[] { new HospitalBeds { Id = 7, Beds = 10, Background = 12 } });
            Assert.That(HealthFacts.BedsTone(HealthFacts.BedsOf(care, 7)), Is.EqualTo(FactTone.Bad));
            Assert.That(HealthFacts.BedsOf(care, 99).Beds, Is.EqualTo(0), "an unknown hospital has none");
            Assert.That(HealthFacts.BedsLine(new HealthFacts.BedFigures(0, 0, 0)), Does.StartWith("No beds"));
        }

        [Test]
        public void CallsAndTheMonthsFiguresAreCounted()
        {
            var care = new HealthCare { Today = 10 };
            Assert.That(HealthFacts.CallsOf(care).Waiting, Is.EqualTo(0));
            care.Report(1, 1, 70, EmergencyCause.Illness, false, 0, 0, dueMs: 1_000_000, draw: 1);
            Assert.That(HealthFacts.CallsOf(care).Waiting, Is.EqualTo(1));
            Assert.That(HealthFacts.OnTimePercent(care.Month), Is.EqualTo(-1), "no ambulance has answered yet");
            care.Month.Emergencies = 4;
            care.Month.ByAmbulance = 4;
            care.Month.Timed = 4;
            care.Month.OnTime = 3;
            Assert.That(HealthFacts.OnTimePercent(care.Month), Is.EqualTo(75));
            Assert.That(HealthFacts.Figures(care), Is.SameAs(care.Month));
            Assert.That(HealthFacts.CallsOf(null).OnCall, Is.EqualTo(0));
        }
    }
}
