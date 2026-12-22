using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Services;

namespace OpenSquare.Tests
{
    /// <summary>The Services tab's figures (issue #684): staff against posts, cost, coverage and response by category and district, and the level's steps. Plain C#.</summary>
    public class ServiceLevelReportTests
    {
        static ServiceRegistry Registry()
        {
            var r = new ServiceRegistry();
            r.Register(new ServiceCategory("health", "Health"));
            r.Register(new ServiceCategory("fire", "Fire"));
            r.Register(new ServiceCategory("police", "Police"));
            r.Register(new ServiceType { Id = "health.clinic", CategoryId = "health", Capacity = 100, Staff = 10, UpkeepCentsPerMonth = 100_000, RangeMetres = 1000 });
            r.Register(new ServiceType { Id = "fire.station", CategoryId = "fire", Capacity = 100, Staff = 20, UpkeepCentsPerMonth = 200_000, RangeMetres = 1000 });
            return r;
        }

        static List<ServiceBuildingSample> Buildings(ServiceRegistry r)
        {
            uint clinic = r.Find("health.clinic").Key, station = r.Find("fire.station").Key;
            return new List<ServiceBuildingSample>
            {
                new ServiceBuildingSample { Id = 1, TypeKey = clinic, District = 1, Open = true, Staffed = 10 },
                new ServiceBuildingSample { Id = 2, TypeKey = clinic, District = 2, Open = true, Staffed = 4 },
                new ServiceBuildingSample { Id = 3, TypeKey = clinic, District = 2, Open = false, Staffed = 0 },
                new ServiceBuildingSample { Id = 4, TypeKey = station, District = 1, Open = true, Staffed = 20 },
            };
        }

        static ServiceLevelRow Row(List<ServiceLevelRow> rows, string id) => rows.Find(x => x.Category.Id == id);

        [Test]
        public void OnlyCategoriesTheTownHasGetARow()
        {
            ServiceRegistry r = Registry();
            List<ServiceLevelRow> rows = ServiceLevelReport.Build(r, Buildings(r), new ServiceLevels(), EconomyMath.BasisPoints, ServiceLevelReport.Town);
            Assert.That(rows.ConvertAll(x => x.Category.Id), Is.EqualTo(new[] { "health", "fire" }), "police has no building: no row, and registry order");
            // A district without a fire station still shows its row, with nothing in it.
            List<ServiceLevelRow> two = ServiceLevelReport.Build(r, Buildings(r), new ServiceLevels(), EconomyMath.BasisPoints, 2);
            Assert.That(Row(two, "fire").Buildings, Is.EqualTo(0));
            Assert.That(Row(two, "fire").Posts, Is.EqualTo(0));
        }

        [Test]
        public void StaffAndPostsAddUpByTownAndByDistrict()
        {
            ServiceRegistry r = Registry();
            var levels = new ServiceLevels();
            List<ServiceLevelRow> town = ServiceLevelReport.Build(r, Buildings(r), levels, EconomyMath.BasisPoints, ServiceLevelReport.Town);
            ServiceLevelRow health = Row(town, "health");
            Assert.That((health.Buildings, health.Closed, health.Staffed, health.Posts, health.FullPosts), Is.EqualTo((3, 1, 14, 20, 20)), "a closed building has no posts");
            Assert.That(health.OpenPosts, Is.EqualTo(6));
            Assert.That(health.WorkersShort, Is.True);
            Assert.That(health.LevelCutsStaff, Is.False);
            Assert.That(health.StaffedBp, Is.EqualTo(7000));

            ServiceLevelRow second = Row(ServiceLevelReport.Build(r, Buildings(r), levels, EconomyMath.BasisPoints, 2), "health");
            Assert.That((second.Buildings, second.Closed, second.Staffed, second.Posts), Is.EqualTo((2, 1, 4, 10)));

            ServiceLevelRow fire = Row(town, "fire");
            Assert.That(fire.OpenPosts, Is.EqualTo(0));
            Assert.That(fire.WorkersShort, Is.False);
            Assert.That(fire.StaffedBp, Is.EqualTo(EconomyMath.BasisPoints));
        }

        [Test]
        public void ALowerLevelCutsThePostsNotTheTypesStaff()
        {
            ServiceRegistry r = Registry();
            var levels = new ServiceLevels();
            levels.Set("health", 5000);
            ServiceLevelRow health = Row(ServiceLevelReport.Build(r, Buildings(r), levels, EconomyMath.BasisPoints, ServiceLevelReport.Town), "health");
            Assert.That(health.LevelBp, Is.EqualTo(5000));
            Assert.That((health.Posts, health.FullPosts), Is.EqualTo((10, 20)));
            Assert.That(health.LevelCutsStaff, Is.True);

            // The department's own level multiplies the category's: half of half.
            ServiceLevelRow both = Row(ServiceLevelReport.Build(r, Buildings(r), levels, 5000, ServiceLevelReport.Town), "health");
            Assert.That(both.Posts, Is.EqualTo(2 + 2), "two open clinics, a quarter of ten staff each");
            Assert.That(Row(ServiceLevelReport.Build(r, Buildings(r), levels, 5000, ServiceLevelReport.Town), "fire").Posts, Is.EqualTo(10), "fire is at full level: half of twenty");
        }

        [Test]
        public void TheCostIsTheRunningCostAtTheLevelPlusTheWagesPaid()
        {
            ServiceRegistry r = Registry();
            var levels = new ServiceLevels();
            ServiceType clinic = r.Find("health.clinic");
            long running = ServiceStaffing.RunningCostCents(clinic);
            Assert.That(running, Is.EqualTo(30_000));

            long Wages(int id) => id * 1000L;
            ServiceLevelRow full = Row(ServiceLevelReport.Build(r, Buildings(r), levels, EconomyMath.BasisPoints, ServiceLevelReport.Town, Wages), "health");
            Assert.That(full.CostCents, Is.EqualTo(2 * running + 1000 + 2000), "two open clinics; the closed one costs nothing and its wages are not counted");

            levels.Set("health", 5000);
            ServiceLevelRow half = Row(ServiceLevelReport.Build(r, Buildings(r), levels, EconomyMath.BasisPoints, ServiceLevelReport.Town, Wages), "health");
            Assert.That(half.CostCents, Is.EqualTo(running + 1000 + 2000), "running costs follow the level; the wages are what the staff hired are paid");

            ServiceLevelRow one = Row(ServiceLevelReport.Build(r, Buildings(r), levels, EconomyMath.BasisPoints, 1, Wages), "health");
            Assert.That(one.CostCents, Is.EqualTo(running / 2 + 1000), "district 1 has one of the clinics");
        }

        [Test]
        public void CoverageAndResponseTimesComeFromTheCallerByDistrict()
        {
            ServiceRegistry r = Registry();
            var asked = new List<(string, int)>();
            double Served(string category, int district)
            {
                asked.Add((category, district));
                return category == "health" ? 0.75 : double.NaN;
            }

            ResponseFigures Responses(string category, int district)
            {
                var f = new ResponseFigures();
                if (category == "fire" && district == 1)
                {
                    f.Add(120);
                    f.Add(240);
                    f.Add(ResponseLog.NeverCame);
                }

                return f;
            }

            List<ServiceLevelRow> rows = ServiceLevelReport.Build(r, Buildings(r), new ServiceLevels(), EconomyMath.BasisPoints, 1, null, Served, Responses);
            Assert.That(Row(rows, "health").Served, Is.EqualTo(0.75));
            Assert.That(double.IsNaN(Row(rows, "fire").Served), Is.True);
            Assert.That(asked, Has.Member(("health", 1)));
            ServiceLevelRow fire = Row(rows, "fire");
            Assert.That(fire.ResponseMinutes, Is.EqualTo(3.0).Within(1e-9));
            Assert.That((fire.Calls, fire.Unanswered), Is.EqualTo((3, 1)));
            Assert.That(double.IsNaN(Row(rows, "health").ResponseMinutes), Is.True, "no calls: nothing to average");
        }

        [Test]
        public void ALevelMovesATenthAtATimeWithinTheLimits()
        {
            Assert.That(ServiceLevelReport.Stepped(10_000, 1), Is.EqualTo(10_000));
            Assert.That(ServiceLevelReport.Stepped(10_000, -1), Is.EqualTo(9000));
            Assert.That(ServiceLevelReport.Stepped(0, -1), Is.EqualTo(0));
            Assert.That(ServiceLevelReport.Stepped(0, 1), Is.EqualTo(1000));
            Assert.That(ServiceLevelReport.Stepped(500, -1), Is.EqualTo(0));
            // A level the console set between tenths first goes to the tenth in the direction asked.
            Assert.That(ServiceLevelReport.Stepped(4550, 1), Is.EqualTo(5000));
            Assert.That(ServiceLevelReport.Stepped(4550, -1), Is.EqualTo(4000));
        }

        [Test]
        public void AnUnknownBuildingTypeIsLeftOut()
        {
            ServiceRegistry r = Registry();
            var buildings = Buildings(r);
            buildings.Add(new ServiceBuildingSample { Id = 9, TypeKey = 12345u, District = 1, Open = true, Staffed = 50 });
            List<ServiceLevelRow> rows = ServiceLevelReport.Build(r, buildings, new ServiceLevels(), EconomyMath.BasisPoints, ServiceLevelReport.Town);
            Assert.That(rows.Count, Is.EqualTo(2));
            Assert.That(Row(rows, "health").Staffed + Row(rows, "fire").Staffed, Is.EqualTo(34));
        }
    }
}
