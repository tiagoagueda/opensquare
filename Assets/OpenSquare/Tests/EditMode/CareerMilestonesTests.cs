using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Scripting;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>The career game's population milestones (issue #647).</summary>
    public class CareerMilestonesTests
    {
        [Test]
        public void MilestonesRiseAndNameWhatTheyOpen()
        {
            for (int i = 0; i < CareerMilestones.All.Count; i++)
            {
                Assert.That(CareerMilestones.All[i].Features, Is.Not.Empty);
                if (i > 0) Assert.That(CareerMilestones.All[i].Population, Is.GreaterThan(CareerMilestones.All[i - 1].Population));
            }
        }

        [Test]
        public void NoFeatureOpensTwice()
        {
            var all = CareerMilestones.LockedAtStart();
            Assert.That(all.Distinct().Count(), Is.EqualTo(all.Count));
        }

        [Test]
        public void TheTownReachesMilestonesAsItGrows()
        {
            Assert.That(CareerMilestones.Reached(0), Is.EqualTo(0));
            Assert.That(CareerMilestones.Reached(299), Is.EqualTo(0));
            Assert.That(CareerMilestones.Reached(300), Is.EqualTo(1));
            Assert.That(CareerMilestones.Reached(1_000_000), Is.EqualTo(CareerMilestones.All.Count));
            Assert.That(CareerMilestones.Next(0).Value.Population, Is.EqualTo(300));
            Assert.That(CareerMilestones.Next(1_000_000), Is.Null);
            Assert.That(CareerMilestones.PopulationFor("service.police"), Is.EqualTo(1000));
            Assert.That(CareerMilestones.PopulationFor("utility.water"), Is.EqualTo(0), "the basics are open from the start");
            Assert.That(CareerMilestones.PopulationFor("tool.terraform"), Is.EqualTo(20_000));
            Assert.That(CareerMilestones.PopulationFor("transport.metro"), Is.EqualTo(50_000), "the big transport opens late");
            Assert.That(CareerMilestones.PopulationFor("transport.airport"), Is.EqualTo(100_000));
            Assert.That(CareerMilestones.PopulationFor("transport.cable_car"), Is.EqualTo(3000));
            Assert.That(CareerMilestones.PopulationFor("transport.ferry"), Is.EqualTo(8000));
            Assert.That(CareerMilestones.PopulationFor("transport.port"), Is.EqualTo(20_000));
        }

        [Test]
        public void TheCareerCardIsPlayableAndNeedsNoScenario()
        {
            Assert.That(NewGameCards.IsAvailable(NewGameCard.Career), Is.True);
            var setup = new GameSetup();
            NewGameCards.Choose(setup, NewGameCard.Sandbox, NewGameCard.Career);
            Assert.That(setup.Career, Is.True);
            Assert.That(setup.Mode, Is.EqualTo(GameMode.Sandbox));
        }

        const string TwoSteps = @"
[big]
name = ""Big""
population = 5000
reward_bp = 400
features = [""service.police"", ""policy.taxes""]

[small]
name = ""Small""
population = 500
features = [""service.fire""]
";

        [Test]
        public void ACareerFileReadsInRisingOrderWhateverItsOrder()
        {
            List<CareerMilestone> steps = CareerMilestones.Parse("test", "career.toml", TwoSteps);
            Assert.That(steps.Select(m => m.Id), Is.EqualTo(new[] { "small", "big" }));
            Assert.That(steps[0].RewardBp, Is.Zero, "no reward is none");
            Assert.That(steps[1].RewardBp, Is.EqualTo(400));
            Assert.That(steps[1].Features, Is.EqualTo(new[] { "service.police", "policy.taxes" }));
        }

        [TestCase("[a]\nname = \"A\"\npopulation = 10\nfeatures = [\"x.y\"]\n[b]\nname = \"B\"\npopulation = 10\nfeatures = [\"x.z\"]\n", "both need")]
        [TestCase("[a]\nname = \"A\"\npopulation = 10\nfeatures = [\"x.y\"]\n[b]\nname = \"B\"\npopulation = 20\nfeatures = [\"x.y\"]\n", "two steps")]
        [TestCase("[a]\nname = \"A\"\npopulation = 10\nfeatures = []\n", "features")]
        [TestCase("[a]\nname = \"A\"\npopulation = 0\nfeatures = [\"x.y\"]\n", "population")]
        [TestCase("[a]\nname = \"A\"\npopulation = 10\nreward_bp = -5\nfeatures = [\"x.y\"]\n", "reward_bp")]
        [TestCase("[a]\nname = \"A\"\npopulation = 10\nreward_bp = 999999999\nfeatures = [\"x.y\"]\n", "reward_bp")]
        [TestCase("[a]\npopulation = 10\nfeatures = [\"x.y\"]\n", "name")]
        [TestCase("[a]\nname = \"A\"\npopulation = 10\nfeatures = [\"nodot\"]\n", "feature")]
        [TestCase("[Bad Id]\nname = \"A\"\npopulation = 10\nfeatures = [\"x.y\"]\n", "")]
        [TestCase("name = \"loose\"\n", "[table]")]
        [TestCase("", "no steps")]
        public void ABrokenCareerFileIsRefusedNamingTheProblem(string toml, string mentions)
        {
            ModException e = Assert.Throws<ModException>(() => CareerMilestones.Parse("test", "career.toml", toml));
            Assert.That(e.Message, Does.Contain("test: career.toml"));
            Assert.That(e.Message, Does.Contain(mentions));
        }

        [Test]
        public void AStepIdLongerThanTheCommandCarriesIsRefused()
        {
            string id = new string('a', CareerMilestones.MaxIdLength + 1);
            string toml = "[" + id + "]\nname = \"A\"\npopulation = 10\nfeatures = [\"x.y\"]\n";
            Assert.Throws<ModException>(() => CareerMilestones.Parse("test", "career.toml", toml));
        }

        [Test]
        public void ATableCanBeUsedAndPutBack()
        {
            try
            {
                CareerMilestones.Use(CareerMilestones.Parse("test", "career.toml", TwoSteps));
                Assert.That(CareerMilestones.All.Count, Is.EqualTo(2));
                Assert.That(CareerMilestones.Find("big").Value.Population, Is.EqualTo(5000));
                Assert.That(CareerMilestones.IndexOf("big"), Is.EqualTo(1));
                Assert.That(CareerMilestones.Find("village"), Is.Null, "the built-in steps are gone while a table is in use");
                Assert.That(CareerMilestones.PopulationFor("policy.taxes"), Is.EqualTo(5000));
                Assert.That(CareerMilestones.Reached(600), Is.EqualTo(1));
            }
            finally
            {
                CareerMilestones.Reset();
            }

            Assert.That(CareerMilestones.All.Count, Is.EqualTo(CareerMilestones.Default.Count));
            Assert.That(CareerMilestones.Find(null), Is.Null);
            Assert.That(CareerMilestones.Find("nope"), Is.Null);
            Assert.That(CareerMilestones.IndexOf("nope"), Is.EqualTo(-1));
        }

        [Test]
        public void TheShippedCareerFileIsTheBuiltInTable()
        {
            string folder = null;
            foreach (string begin in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(begin); d != null && folder == null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", "core.rules");
                    if (Directory.Exists(candidate)) folder = candidate;
                }
            }

            Assert.That(folder, Is.Not.Null, "core.rules not found");
            using ModPackage package = ModPackage.Open(folder);
            Assert.That(package.Manifest.Career, Is.EqualTo(new[] { "career/career.toml" }));
            var errors = new List<string>();
            IReadOnlyList<CareerMilestone> shipped = CareerMilestones.Load(new[] { package }, errors);
            Assert.That(errors, Is.Empty);
            Assert.That(shipped.Count, Is.EqualTo(CareerMilestones.Default.Count));
            for (int i = 0; i < shipped.Count; i++)
            {
                Assert.That(shipped[i].Id, Is.EqualTo(CareerMilestones.Default[i].Id));
                Assert.That(shipped[i].Name, Is.EqualTo(CareerMilestones.Default[i].Name));
                Assert.That(shipped[i].Population, Is.EqualTo(CareerMilestones.Default[i].Population));
                Assert.That(shipped[i].RewardBp, Is.EqualTo(CareerMilestones.Default[i].RewardBp));
                Assert.That(shipped[i].Features, Is.EqualTo(CareerMilestones.Default[i].Features));
            }
        }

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

        [Test]
        public void EveryStepPaysAGrantThatRisesWithTheStepAndScalesWithTheCash()
        {
            long last = 0;
            foreach (CareerMilestone m in CareerMilestones.Default)
            {
                long cents = CareerMilestones.RewardCents(m, 15_000_000_00);
                Assert.That(cents, Is.GreaterThan(last), m.Id);
                last = cents;
            }

            CareerMilestone first = CareerMilestones.Default[0];
            Assert.That(CareerMilestones.RewardCents(first, 15_000_000_00), Is.EqualTo(150_000_00), "1% of the starting cash");
            Assert.That(CareerMilestones.RewardCents(first, 0), Is.Zero, "no cash, no grant");
            Assert.That(CareerMilestones.RewardLine("town"), Is.EqualTo("grant:career_town"));
        }

        [Test]
        public void EveryBuiltInPolicyGroupOpensAtAStepAndTheRestNeverLock()
        {
            var locked = CareerMilestones.LockedAtStart();
            foreach (PolicyDefinition d in PolicyDefaults.All())
            {
                Assert.That(locked, Has.Member(CareerMilestones.PolicyFeature(d.Category)), d.Id);
            }

            Assert.That(CareerMilestones.PopulationFor("policy.traffic"), Is.EqualTo(CareerMilestones.PopulationFor("policy.parking")));
            Assert.That(CareerMilestones.PopulationFor("policy.taxes"), Is.GreaterThan(CareerMilestones.PopulationFor("policy.parking")));
            Assert.That(CareerMilestones.PopulationFor("policy.transport"), Is.GreaterThan(CareerMilestones.PopulationFor("policy.taxes")));
            Assert.That(CareerMilestones.PolicyFeature(null), Is.EqualTo("policy.general"));
            Assert.That(CareerMilestones.PopulationFor("policy.speed_limit"), Is.Zero, "a policy is locked by its group, not one by one");
        }
    }
}
