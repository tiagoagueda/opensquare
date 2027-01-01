using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Services;
using OpenSquare.Scripting;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>The base game's health services (core.europe-services services/health.lua, issue #289), loaded the way a game loads them.</summary>
    public class HealthServiceContentTests
    {
        [Test]
        public void EveryHospitalHasRoomForItsWholeCatchment()
        {
            string packages = Path.Combine(Application.streamingAssetsPath, "Packages");
            var opened = new List<ModPackage>();
            try
            {
                // The shared categories first: the region packs add types to them.
                opened.Add(ModPackage.Open(Path.Combine(packages, "core.europe-services")));
                foreach (string folder in Directory.GetDirectories(packages, "core.region-*"))
                {
                    opened.Add(ModPackage.Open(folder));
                }

                var errors = new List<string>();
                ServiceRegistry r = ServiceContent.LoadRegistry(opened, SimClock.Create(42, GameCalendar.DefaultStartMs), errors);
                Assert.That(errors, Is.Empty, string.Join("\n", errors));

                int hospitals = 0;
                foreach (ServiceType t in r.Types)
                {
                    if (t.CategoryId != HealthRules.HospitalCategory || t.Capacity <= 0) continue;
                    hospitals++;
                    int beds = HealthRules.BedsOf(t, 10_000, true);
                    int occupied = (int)((long)t.Capacity * HealthRules.InpatientsPer100k / 100_000);
                    Assert.That(beds, Is.GreaterThan(0), t.Id);
                    Assert.That(HealthRules.OccupancyBp(occupied, beds), Is.LessThan(10_000), $"{t.Id}: full at its rated capacity");
                }

                Assert.That(hospitals, Is.GreaterThanOrEqualTo(9), "one for each region of the base game");
            }
            finally
            {
                foreach (ModPackage p in opened) p.Dispose();
            }
        }

        [Test]
        public void ClinicsAndHospitalsLoadWithBedsAndAmbulances()
        {
            string folder = Path.Combine(Application.streamingAssetsPath, "Packages", "core.europe-services");
            using ModPackage package = ModPackage.Open(folder);
            var errors = new List<string>();
            ServiceRegistry r = ServiceContent.LoadRegistry(new[] { package }, SimClock.Create(42, GameCalendar.DefaultStartMs), errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));

            Assert.That(r.FindCategory(HealthRules.ClinicCategory), Is.Not.Null);
            Assert.That(r.FindCategory(HealthRules.HospitalCategory), Is.Not.Null);
            foreach (string id in new[] { "health.centre", "health.clinic" })
            {
                ServiceType t = r.Find(id);
                Assert.That(t, Is.Not.Null, id);
                Assert.That(t.CategoryId, Is.EqualTo(HealthRules.ClinicCategory));
                Assert.That(t.PointsOf(ServiceEffects.Healthcare), Is.GreaterThan(60), $"{id} beats the region's floor");
                Assert.That(t.Beds, Is.EqualTo(0));
            }

            ServiceType hospital = r.Find("health.hospital");
            Assert.That(hospital.CategoryId, Is.EqualTo(HealthRules.HospitalCategory));
            Assert.That(hospital.Beds, Is.EqualTo(350));
            Assert.That(hospital.Vehicles, Is.Not.Null);
            Assert.That(hospital.Vehicles.Kind, Is.EqualTo("ambulance"));
            Assert.That(hospital.Vehicles.Count, Is.GreaterThan(0));

            Assert.That(r.ForAsset("core.europe-city/hospital")?.Id, Is.EqualTo("health.hospital"));
            Assert.That(r.ForAsset("core.europe-city/health-centre")?.Id, Is.EqualTo("health.centre"));
            Assert.That(r.ForAsset("core.europe-services/medical-clinic")?.Id, Is.EqualTo("health.clinic"));

            // The air ambulance (issue #221): a heliport of the hospitals with one helicopter and no homes of its own.
            ServiceType air = r.Find("health.air-ambulance");
            Assert.That(air, Is.Not.Null);
            Assert.That(air.CategoryId, Is.EqualTo(HealthRules.HospitalCategory));
            Assert.That(air.Capacity, Is.EqualTo(0));
            Assert.That(air.Beds, Is.EqualTo(0));
            Assert.That(air.Vehicles.Flies, Is.True);
            Assert.That(air.Vehicles.SpeedKmh, Is.GreaterThan(hospital.Vehicles.SpeedKmh));
            Assert.That(air.Vehicles.LaunchSeconds, Is.GreaterThan(0));
            Assert.That(r.ForAsset("core.europe-services/heliport")?.Id, Is.EqualTo("health.air-ambulance"));

            // An ambulance station apart from the hospitals (issue #890): road ambulances, no beds and no homes of its own.
            ServiceType station = r.Find("health.ambulance-station");
            Assert.That(station, Is.Not.Null);
            Assert.That(station.CategoryId, Is.EqualTo(HealthRules.HospitalCategory));
            Assert.That(station.Capacity, Is.EqualTo(0));
            Assert.That(station.Beds, Is.EqualTo(0));
            Assert.That(station.Vehicles.Kind, Is.EqualTo("ambulance"));
            Assert.That(station.Vehicles.Flies, Is.False);
            Assert.That(station.Vehicles.Count, Is.GreaterThan(0));
            Assert.That(r.ForAsset("core.europe-services/ambulance-station")?.Id, Is.EqualTo("health.ambulance-station"));
        }
    }
}
