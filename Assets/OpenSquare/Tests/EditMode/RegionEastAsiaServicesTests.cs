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
    /// <summary>The East Asia pack's own public services (core.region-east-asia services/east-asia.lua, #969), loaded the way a game loads them.</summary>
    public class RegionEastAsiaServicesTests
    {
        [Test]
        public void EveryServiceTypeLoadsWithItsBuildingAndVehicles()
        {
            string folder = Path.Combine(Application.streamingAssetsPath, "Packages", "core.region-east-asia");
            using ModPackage package = ModPackage.Open(folder);
            var errors = new List<string>();
            ServiceRegistry r = ServiceContent.LoadRegistry(new[] { package }, SimClock.Create(42, GameCalendar.DefaultStartMs), errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));

            (string id, string category, string asset, string vehicles)[] expected =
            {
                ("education.primary.east-asia", "education.primary", "ea-primary-school", null),
                ("education.secondary.east-asia", "education.secondary", "ea-secondary-school", null),
                ("health.clinic.east-asia", "health", "ea-clinic", null),
                ("health.hospital.east-asia", "hospitals", "ea-hospital", "ambulance"),
                ("police.koban", "police", "ea-police-box", "police"),
                ("fire.station.east-asia", "fire", "ea-fire-station", "fire"),
                ("civic.ward_office", "civic", "ea-ward-office", null),
                ("worship.shrine", "worship", "ea-shrine", null),
                ("worship.buddhist_temple", "worship", "ea-temple", null),
            };
            foreach ((string id, string category, string asset, string vehicles) in expected)
            {
                ServiceType t = r.Find(id);
                Assert.That(t, Is.Not.Null, id);
                Assert.That(t.CategoryId, Is.EqualTo(category), id);
                Assert.That(r.ForAsset("core.region-east-asia/" + asset)?.Id, Is.EqualTo(id));
                if (vehicles == null) continue;
                Assert.That(t.Vehicles, Is.Not.Null, id);
                Assert.That(t.Vehicles.Kind, Is.EqualTo(vehicles), id);
                Assert.That(t.Vehicles.Asset, Does.StartWith("core.region-east-asia/ea-"), id);
            }
        }
    }
}
