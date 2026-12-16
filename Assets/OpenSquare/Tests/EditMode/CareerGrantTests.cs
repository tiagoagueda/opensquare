using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>The career game's steps as the rules apply them (issue #647): unlocks by id, the state's grant, policy groups.</summary>
    public class CareerGrantTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Career Grant Test World");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, GameCalendar.ToMilliseconds(2027, 4, 14, 12)));
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            EconomySession.Start(42, GameCalendar.DefaultStartMs, false);
            Entity e = RulesStateAccess.GetOrCreate(Em);
            Em.SetComponentData(e, new RulesState { Mode = UnlockMode.CareerUnlocks });
            foreach (string f in CareerMilestones.LockedAtStart())
            {
                Em.GetBuffer<LockedFeature>(e).Add(new LockedFeature { Id = new FixedString64Bytes(f) });
            }
        }

        [TearDown]
        public void TearDown()
        {
            EconomySession.Reset();
            CareerMilestones.Reset();
            m_World.Dispose();
        }

        [Test]
        public void AStepOpensWhatItNamesAndPaysItsGrantOnce()
        {
            MunicipalBudget budget = EconomySession.Current.Budget;
            long before = budget.BalanceCents;
            CareerMilestone town = CareerMilestones.Find("town").Value;
            new CareerMilestoneCommand("town").Apply(Em, 0);

            Assert.That(RulesStateAccess.IsUnlocked(Em, "transport.tram"), Is.True);
            Assert.That(RulesStateAccess.IsUnlocked(Em, "policy.parking"), Is.True, "the policy group opens with the step");
            Assert.That(RulesStateAccess.IsUnlocked(Em, "policy.taxes"), Is.False, "the next group stays shut");
            Assert.That(RulesStateAccess.IsUnlocked(Em, "service.fire"), Is.False, "an earlier step is not opened by a later one's command");
            long grant = CareerMilestones.RewardCents(town, budget.Rules.StartingCashCents);
            Assert.That(grant, Is.GreaterThan(0));
            Assert.That(budget.BalanceCents - before, Is.EqualTo(grant));

            new CareerMilestoneCommand("town").Apply(Em, 1);
            Assert.That(budget.BalanceCents - before, Is.EqualTo(grant), "a second command for the same step pays nothing");
        }

        [Test]
        public void AnIdTheTableDoesNotHaveChangesNothing()
        {
            long before = EconomySession.Current.Budget.BalanceCents;
            new CareerMilestoneCommand("no-such-step").Apply(Em, 0);
            new CareerMilestoneCommand("").Apply(Em, 0);
            new CareerMilestoneCommand(null).Apply(Em, 0);
            Assert.That(RulesStateAccess.IsUnlocked(Em, "service.fire"), Is.False);
            Assert.That(EconomySession.Current.Budget.BalanceCents, Is.EqualTo(before));
        }

        [Test]
        public void ATableReorderedByAModStillOpensTheStepByItsId()
        {
            // Two steps in the reverse of the built-in order, as a mod's table might be.
            CareerMilestones.Use(new[]
            {
                new CareerMilestone("city", 20000, "City", 0, "", "tool.terraform"),
                new CareerMilestone("village", 300, "Village", 0, "", "service.fire"),
            });
            new CareerMilestoneCommand("village").Apply(Em, 0);
            Assert.That(RulesStateAccess.IsUnlocked(Em, "service.fire"), Is.True);
            Assert.That(RulesStateAccess.IsUnlocked(Em, "tool.terraform"), Is.False);
        }

        [Test]
        public void ATooLongOrMissingIdFailsValidation()
        {
            Assert.That(new CareerMilestoneCommand("town").Validate(), Is.Null);
            Assert.That(new CareerMilestoneCommand(null).Validate(), Is.Not.Null);
            Assert.That(new CareerMilestoneCommand("").Validate(), Is.Not.Null);
            Assert.That(new CareerMilestoneCommand(new string('x', 5000)).Validate(), Is.Not.Null, "a hostile peer's id is refused before it is applied");
        }

        [Test]
        public void ALockedPolicyGroupRefusesEnactingWithTheResidentsNeeded()
        {
            string why = FeatureGate.PolicyRefusal(Em, "speed_limit", "traffic", false);
            Assert.That(why, Does.Contain("3000").Or.Contain("3 000").Or.Contain("3,000"));
            Assert.That(FeatureGate.PolicyRefusal(Em, "speed_limit", "traffic", true), Is.Null, "the scenario editor enacts anything");
            Assert.That(FeatureGate.PolicyRefusal(Em, "a_mod_policy", "a_mod_group", false), Is.Null, "a group no step names is open");
            new CareerMilestoneCommand("town").Apply(Em, 0);
            Assert.That(FeatureGate.PolicyRefusal(Em, "speed_limit", "traffic", false), Is.Null);
            Assert.That(FeatureGate.PolicyRefusal(Em, new string('p', 80), "traffic", false), Is.Null, "an id too long to name a feature is not locked one by one");
        }

        [Test]
        public void ALockedTileSaysWhichStepOpensIt()
        {
            string reason = FeatureGate.CareerReason(Em, "transport.rail");
            Assert.That(reason, Does.Contain("Large town"));
            Assert.That(reason, Does.Contain("8000").Or.Contain("8 000").Or.Contain("8,000"));
            Assert.That(FeatureGate.CareerReason(Em, "utility.water"), Is.Null, "a basic is open");
            new CareerMilestoneCommand("large-town").Apply(Em, 0);
            Assert.That(FeatureGate.CareerReason(Em, "transport.rail"), Is.Null, "an open feature has no reason");
        }

        [Test]
        public void ThePluginQueryListsTheStepsAndWhichAreOpen()
        {
            new CareerMilestoneCommand("village").Apply(Em, 0);
            var steps = OpenSquare.Scripting.CareerSystem.Query(id => RulesStateAccess.IsUnlocked(Em, id));
            Assert.That(steps.Count, Is.EqualTo(CareerMilestones.All.Count));
            var first = (System.Collections.Generic.Dictionary<string, object>)steps[0];
            var second = (System.Collections.Generic.Dictionary<string, object>)steps[1];
            Assert.That(first["id"], Is.EqualTo("village"));
            Assert.That(first["open"], Is.True);
            Assert.That(second["open"], Is.False);
        }
    }
}
