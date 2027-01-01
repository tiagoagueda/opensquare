using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Scripting;
using OpenSquare.Simulation.People;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>The shipped services beside the career steps, and what counts as a bar (#1868). Needs the Lua services and the simulation, so Unity only.</summary>
    public sealed class ServiceContentRulesTests
    {
        static OpeningHours BarHours => new OpeningHours(21 * 60, 4 * 60, OpeningHours.EveryDay);

        /// <summary>
        /// Every service category of the shipped services is opened by a step, except those the test names as open from
        /// the start (rubbish collection: a new town has it). A category no step lists is open from the start without
        /// anyone choosing that, so a new one must be put in a step or named here (#1858).
        /// </summary>
        [Test]
        public void EveryServiceCategoryIsOpenedByAStepOrNamedAsOpenFromTheStart()
        {
            string[] openFromStart = { "garbage" };
            string packages = Path.Combine(Application.streamingAssetsPath, "Packages");
            var opened = new List<ModPackage>();
            try
            {
                foreach (string id in new[] { "core.europe-services", "core.europe-parks", "core.europe-waste" })
                {
                    opened.Add(ModPackage.Open(Path.Combine(packages, id)));
                }

                var errors = new List<string>();
                ServiceRegistry registry = ServiceContent.LoadRegistry(opened, SimClock.Create(42, GameCalendar.DefaultStartMs), errors);
                Assert.That(errors, Is.Empty, string.Join("\n", errors));
                Assert.That(registry.Categories.Count, Is.GreaterThan(10));
                var locked = CareerMilestones.LockedAtStart();
                foreach (ServiceCategory category in registry.Categories)
                {
                    string feature = "service." + category.Id;
                    if (Array.IndexOf(openFromStart, category.Id) >= 0)
                    {
                        Assert.That(locked, Has.No.Member(feature), category.Id + ": named as open from the start, so no step may list it");
                    }
                    else
                    {
                        Assert.That(locked, Has.Member(feature), category.Id + ": no career step opens it");
                    }
                }
            }
            finally
            {
                foreach (ModPackage p in opened) p.Dispose();
            }
        }

        /// <summary>The base hospital holds 350 patients at full staff, as the European district hospital does (#1868).</summary>
        [Test]
        public void TheBaseHospitalHasBeds()
        {
            using ModPackage package = ModPackage.Open(Path.Combine(Application.streamingAssetsPath, "Packages", "core.region-oceania"));
            var errors = new List<string>();
            ServiceRegistry registry = ServiceContent.LoadRegistry(new[] { package }, SimClock.Create(42, GameCalendar.DefaultStartMs), errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            ServiceType hospital = registry.Find("oc.health.hospital");
            Assert.That(hospital, Is.Not.Null);
            Assert.That(hospital.Beds, Is.EqualTo(350));
        }

        /// <summary>Night crime comes from bars and clubs, not from restaurants that close at 23:00 (#1868).</summary>
        [Test]
        public void NightCrimeComesFromBarsNotRestaurants()
        {
            Assert.That(CrimeSession.IsNightlifeSource(BarHours), Is.True);
            Assert.That(CrimeSession.IsNightlifeSource(OpeningHours.For(IndustryKind.Service)), Is.False, "a restaurant open 10:00 to 23:00");
            Assert.That(CrimeSession.IsNightlifeSource(OpeningHours.Always), Is.False);
        }
    }
}
