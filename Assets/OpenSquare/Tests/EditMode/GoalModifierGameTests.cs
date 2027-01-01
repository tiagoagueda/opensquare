using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Goals;
using OpenSquare.Core.People;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.People;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>What the challenge modifiers do to the running game (issue #654): the locked features, loans, disasters and cars.</summary>
    public class GoalModifierGameTests
    {
        GameSetup m_Before;

        [SetUp]
        public void SetUp()
        {
            m_Before = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            GoalRunSession.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            GameSetup.Current = m_Before;
            GoalRunSession.Reset();
        }

        static void Play(params string[] modifiers) =>
            GoalRunSession.Current = GoalRun.Start(GoalModifiers.Of(modifiers, GoalModifiers.BuiltIn), string.Empty, 0, 0);

        [Test]
        public void TheModifiersLockTheFeaturesTheToolsAskFor()
        {
            Assert.That(GoalModifiers.ParkingFeature, Is.EqualTo(Features.Parking));
            Assert.That(GoalModifiers.BridgeFeature, Is.EqualTo(Features.Bridge));
            Assert.That(GoalModifiers.MotorwayFeature, Is.EqualTo(Features.Motorway));
        }

        [Test]
        public void ALockedFeatureIsRefusedWithTheModifiersNameAndNeverUnlocked()
        {
            using var world = new World("GoalModifierGameTests");
            EntityManager em = world.EntityManager;
            RulesStateAccess.GetOrCreate(em);
            Assert.That(FeatureGate.Refusal(em, Features.Parking, false), Is.Null);
            Play(GoalModifiers.CarFree);
            Assert.That(FeatureGate.Refusal(em, Features.Parking, false), Does.Contain("Car-free"));
            new UnlockFeatureCommand(Features.Parking).Apply(em, 0);
            Assert.That(RulesStateAccess.IsUnlocked(em, Features.Parking), Is.False);
            Assert.That(FeatureGate.Refusal(em, Features.Bridge, false), Is.Null, "nothing else is locked");
        }

        [Test]
        public void NoMotorwaysRefusesMotorwaysOnly()
        {
            using var world = new World("GoalModifierGameTests");
            EntityManager em = world.EntityManager;
            RulesStateAccess.GetOrCreate(em);
            var motorway = new CrossSection { Class = RoadClass.Motorway };
            Assert.That(BuildRoadCommand.MotorwayRefusal(em, motorway, false), Is.Null);
            Play(GoalModifiers.NoMotorways);
            Assert.That(BuildRoadCommand.MotorwayRefusal(em, motorway, false), Does.Contain("No motorways"));
            Assert.That(BuildRoadCommand.MotorwayRefusal(em, new CrossSection { Class = RoadClass.Local }, false), Is.Null);
        }

        [Test]
        public void NoBankLendsOnATightBudget()
        {
            long now = GameCalendar.DefaultStartMs;
            Assert.That(new MunicipalBudget(new FixedFiscalRules(), now) { MinimumDebtLimitCents = 1_000_000_00 }.TakeLoan(1_000_00, 5, now), Is.Null);
            Play(GoalModifiers.TightBudget);
            var budget = new MunicipalBudget(new FixedFiscalRules(), now) { MinimumDebtLimitCents = 1_000_000_00 };
            long before = budget.BalanceCents;
            Assert.That(budget.TakeLoan(1_000_00, 5, now), Does.Contain("Tight budget"));
            Assert.That(budget.BalanceCents, Is.EqualTo(before));
        }

        [Test]
        public void ATightBudgetCutsAStartingCitysMoneyToAQuarter()
        {
            var rules = new FixedFiscalRules { StartingCashCents = 1_000_000_00 };
            var budget = new MunicipalBudget(rules, GameCalendar.DefaultStartMs);
            budget.OpenStartingCity(null);
            Assert.That(budget.BalanceCents, Is.EqualTo(1_000_000_00), "without the modifier nothing changes");
            Play(GoalModifiers.TightBudget);
            budget.OpenStartingCity(null);
            Assert.That(budget.BalanceCents, Is.EqualTo(250_000_00));
            Assert.That(GoalModifiers.TightStart(-500), Is.EqualTo(-500), "a debt stays whole");
        }

        [Test]
        public void AStartingCityBeginsWithTheMoneyItsScenarioNames()
        {
            var budget = new MunicipalBudget(new FixedFiscalRules { StartingCashCents = 1_000_000_00 }, GameCalendar.DefaultStartMs);
            budget.OpenStartingCity(200_000_00);
            Assert.That(budget.BalanceCents, Is.EqualTo(200_000_00), "River town's card and its treasury agree (#1793)");
            Play(GoalModifiers.TightBudget);
            budget.OpenStartingCity(200_000_00);
            Assert.That(budget.BalanceCents, Is.EqualTo(50_000_00));
        }

        [Test]
        public void TheModifiersAreReadBeforeTheEconomyTheyCut()
        {
            Assert.That(new GoalRunSaveSection().Order, Is.LessThan(new OpenSquare.Simulation.Economy.EconomySaveSection().Order));
        }

        [Test]
        public void FrequentDisastersStayOnAndFrequent()
        {
            Play(GoalModifiers.FrequentDisasters);
            GameSetup.Current.Disasters = DisasterSetting.On;
            GameSetup.Current.DisasterFrequency = GoalModifiers.DisasterFrequency;
            new SetDisastersCommand(false, 3f).Apply(default, 0);
            new SetDisastersCommand(true, 1f).Apply(default, 0);
            Assert.That(GameSetup.Current.Disasters, Is.EqualTo(DisasterSetting.On));
            Assert.That(GameSetup.Current.DisasterFrequency, Is.EqualTo(GoalModifiers.DisasterFrequency));
        }

        [Test]
        public void ACarFreeHouseholdWantsNoCar()
        {
            int today = (int)GameCalendar.DayNumber(GameCalendar.DefaultStartMs);
            var household = new Household { Id = 7, MonthlyIncomeCents = 900_000 };
            using var members = new NativeArray<Person>(Enumerable.Repeat(new Person { BirthDay = today - 40 * 365 }, 2).ToArray(), Allocator.Temp);
            Assert.That(HouseholdOps.CarTarget(household, members, today), Is.GreaterThan(0), "a rich couple");
            Play(GoalModifiers.CarFree);
            Assert.That(HouseholdOps.CarTarget(household, members, today), Is.EqualTo(0));
        }
    }
}
