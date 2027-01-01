using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Modding;
using OpenSquare.Core.People;
using OpenSquare.Core.Services;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Services;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>The base game's police posts, stations and headquarters (core.europe-services services/police.lua, issue #285), loaded the way a game loads them.</summary>
    public class PoliceServiceContentTests
    {
        [Test]
        public void PoliceBuildingsGiveSafetyAndKeepPatrolCars()
        {
            string folder = Path.Combine(Application.streamingAssetsPath, "Packages", "core.europe-services");
            using ModPackage package = ModPackage.Open(folder);
            var errors = new List<string>();
            ServiceRegistry r = ServiceContent.LoadRegistry(new[] { package }, SimClock.Create(42, GameCalendar.DefaultStartMs), errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Assert.That(r.FindCategory(PoliceRules.Category), Is.Not.Null);

            (string id, string asset)[] expected =
            {
                ("police.post", "core.europe-services/police-post"),
                ("police.station", "core.europe-city/police-station"),
                ("police.headquarters", "core.europe-services/police-headquarters"),
            };
            int lastCars = 0;
            foreach ((string id, string asset) in expected)
            {
                ServiceType t = r.Find(id);
                Assert.That(t, Is.Not.Null, id);
                Assert.That(t.CategoryId, Is.EqualTo(PoliceRules.Category), id);
                Assert.That(t.PointsOf(PoliceRules.SafetyEffect), Is.GreaterThan(0), id);
                Assert.That(t.Vehicles, Is.Not.Null, id);
                Assert.That(t.Vehicles.Kind, Is.EqualTo("police"), id);
                Assert.That(t.Vehicles.Count, Is.GreaterThan(lastCars), $"{id}: bigger buildings keep more cars");
                lastCars = t.Vehicles.Count;
                Assert.That(t.TravelMode, Is.EqualTo(ServiceTravel.Drive), id);
                Assert.That(r.ForAsset(asset)?.Id, Is.EqualTo(id));
            }

            // Police air support (issue #221): a heliport with one helicopter, covering no homes.
            ServiceType air = r.Find("police.air-support");
            Assert.That(air, Is.Not.Null);
            Assert.That(air.CategoryId, Is.EqualTo(PoliceRules.Category));
            Assert.That(air.Capacity, Is.EqualTo(0));
            Assert.That(air.Vehicles.Flies, Is.True);
            Assert.That(r.ForAsset("core.europe-services/police-heliport")?.Id, Is.EqualTo("police.air-support"));
        }

        [Test]
        public void SeriousCrimesTakeMoneyFromHomesNearAndHurtPeopleOnce()
        {
            using var world = new World("crime victims");
            EntityManager em = world.EntityManager;
            SimClock clock = SimClock.Create(42, GameCalendar.DefaultStartMs);
            Entity Home(uint id, float x, long cash)
            {
                Entity e = em.CreateEntity(typeof(Household));
                em.SetComponentData(e, new Household { Id = id, HomeId = (int)id, HomePosition = new float3(x, 0f, 500f), CashCents = cash });
                em.AddBuffer<Person>(e).Add(new Person { Id = id, JobId = -1, BirthDay = (int)clock.DayNumber - 40 * 365 });
                return e;
            }

            Entity rich = Home(1, 500f, 10_000_000), poor = Home(2, 520f, 1_000), debtor = Home(3, 480f, -5_000), far = Home(4, 3_000f, 10_000_000);
            var set = new NumberLayerSet(0f, 0f, 4096f, 4096f, 32f);
            NumberLayer crime = Crime.Layer(set);
            crime.Splat(500f, 500f, 100f, 100f, NumberFalloff.Flat, NumberCombine.Replace);
            var police = new PoliceDepartment { Seed = 42 };
            var dispatcher = new ServiceDispatcher();
            police.RollIncidents(dispatcher, crime, 0, 0, 1, cars: false);
            for (int hour = 1; hour <= 4_000; hour++) police.RollIncidents(dispatcher, crime, hour, 0, 1, cars: false);
            Assert.That(police.HarmCount, Is.GreaterThan(10));

            var care = new HealthCare();
            PoliceSystem.ApplyHarms(em, police, null, care, clock);
            long Cash(Entity e) => em.GetComponentData<Household>(e).CashCents;
            long lost = 10_000_000 - Cash(rich) + 1_000 - Cash(poor);
            Assert.That(lost, Is.EqualTo(police.Stats.LossCents).And.GreaterThan(0), "what was lost is what was counted");
            Assert.That(Cash(poor), Is.InRange(0, 1_000), "no more than they have");
            Assert.That(Cash(debtor), Is.EqualTo(-5_000), "nothing to take");
            Assert.That(Cash(far), Is.EqualTo(10_000_000), "far from it");
            Assert.That(police.Stats.Hurt, Is.EqualTo(care.Pending.Count).And.GreaterThan(0));

            long after = Cash(rich);
            PoliceSystem.ApplyHarms(em, police, null, care, clock);
            Assert.That(Cash(rich), Is.EqualTo(after), "booked once");
        }
    }
}
