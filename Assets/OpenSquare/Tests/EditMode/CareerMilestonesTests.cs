using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Setup;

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
    }
}
