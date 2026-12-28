using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The modifiers of a new game and what a running one keeps of them (issues #654, #658, #811). Unity-free.</summary>
    public class GoalRunTests
    {
        [SetUp]
        [TearDown]
        public void Clear()
        {
            GoalModifiers.Clear();
            GoalRunSession.Reset();
        }

        static GoalModifier Modifier(string id, int bonus = 10, params string[] locks) => new GoalModifier { Id = id, Name = id, BonusPercent = bonus, Locks = locks };

        static GoalRun Run(params string[] ids) => GoalRun.Start(GoalModifiers.Of(ids, GoalModifiers.All()), "OSQ-1", 240, 10);

        [Test]
        public void TheFiveBuiltInModifiersAreOfferedFirstAndASourceAddsItsOwnOnce()
        {
            GoalModifiers.Register("plugins", () => new[] { Modifier("p/a:x"), Modifier(GoalModifiers.CarFree), Modifier(""), null, Modifier("p/a:x") });
            Assert.That(GoalModifiers.All().Select(m => m.Id), Is.EqualTo(new[] { "car_free", "island", "tight_budget", "no_motorways", "frequent_disasters", "p/a:x" }));
            foreach (GoalModifier m in GoalModifiers.BuiltIn)
            {
                Assert.That(m.Name, Is.Not.Empty, m.Id);
                Assert.That(m.Detail, Is.Not.Empty, m.Id);
                Assert.That(m.BonusPercent, Is.InRange(1, GoalModifiers.MaxBonusPercent), m.Id);
            }

            GoalModifiers.Unregister("plugins");
            Assert.That(GoalModifiers.All().Count, Is.EqualTo(5));
        }

        [Test]
        public void ChosenModifiersComeInTheOrderOfferedAndTheMissingAreNamed()
        {
            var missing = new List<string>();
            List<GoalModifier> chosen = GoalModifiers.Of(new[] { "gone/p:x", "no_motorways", "car_free", "car_free", null }, GoalModifiers.All(), missing);
            Assert.That(chosen.Select(m => m.Id), Is.EqualTo(new[] { "car_free", "no_motorways" }));
            Assert.That(missing, Is.EqualTo(new[] { "gone/p:x" }));
        }

        [Test]
        public void TheTightBudgetAndTheDisastersChangeTheSetupAndNothingElseDoes()
        {
            var setup = new GameSetup { Modifiers = new[] { GoalModifiers.TightBudget, GoalModifiers.FrequentDisasters }, StartMoneyPercent = 200, StartMoneyCents = 1_000_000, DisasterFrequency = 1f, DisasterKinds = new[] { "flood=0" } };
            GoalModifiers.Apply(setup);
            Assert.That(setup.StartMoneyPercent, Is.EqualTo(GoalModifiers.TightStartMoneyPercent));
            Assert.That(setup.StartMoneyCents, Is.LessThan(1_000_000));
            Assert.That(setup.Disasters, Is.EqualTo(DisasterSetting.On));
            Assert.That(setup.DisasterFrequency, Is.EqualTo(3f));
            Assert.That(setup.DisasterKinds, Is.Empty);

            var often = new GameSetup { Modifiers = new[] { GoalModifiers.FrequentDisasters }, DisasterFrequency = 4.5f };
            GoalModifiers.Apply(often);
            Assert.That(often.DisasterFrequency, Is.EqualTo(4.5f), "more than the least stays");

            var plain = new GameSetup { Modifiers = new[] { GoalModifiers.CarFree }, StartMoneyPercent = 200 };
            GoalModifiers.Apply(plain);
            Assert.That(plain.StartMoneyPercent, Is.EqualTo(200));
        }

        [Test]
        public void AnIslandHasSeaOnEverySideAndKeepsTheRest()
        {
            ProceduralSettings ground = ProceduralSettings.Default(3);
            ground.HillHeight = 90f;
            Assert.That(GoalModifiers.IsIsland(ground), Is.False);
            GoalModifiers.ApplyIsland(ref ground);
            Assert.That((ground.North, ground.East, ground.South, ground.West), Is.EqualTo((SideKind.Sea, SideKind.Sea, SideKind.Sea, SideKind.Sea)));
            Assert.That(ground.Layout, Is.EqualTo(MapLayout.Sides));
            Assert.That(ground.Middle, Is.EqualTo(MiddleKind.Land));
            Assert.That(ground.HillHeight, Is.EqualTo(90f));
            ground.Middle = MiddleKind.Lake;
            GoalModifiers.ApplyIsland(ref ground);
            Assert.That(ground.Middle, Is.EqualTo(MiddleKind.Lake), "a lake in the middle of the island is the player's choice");
            Assert.That(GoalModifiers.IsIsland(ground), Is.True);
            ground.North = SideKind.River;
            Assert.That(GoalModifiers.IsIsland(ground), Is.False);
        }

        [Test]
        public void ARunAddsTheBonusesAndLocksTheFeatures()
        {
            GoalRun run = Run("car_free", "no_motorways", "tight_budget");
            Assert.That(run.BonusPercent, Is.EqualTo(40 + 15 + 30));
            Assert.That(run.LockedBy(GoalModifiers.ParkingFeature).Id, Is.EqualTo("car_free"));
            Assert.That(run.LockedBy(GoalModifiers.MotorwayFeature).Id, Is.EqualTo("no_motorways"));
            Assert.That(run.LockedBy(GoalModifiers.BridgeFeature), Is.Null);
            Assert.That(run.LockedBy(null), Is.Null);
            Assert.That(run.Has("tight_budget"), Is.True);
            Assert.That(run.Has("island"), Is.False);
            Assert.That(new GoalRun().LockedBy(GoalModifiers.ParkingFeature), Is.Null, "a game without modifiers");
        }

        [Test]
        public void ABonusOutOfRangeIsBroughtIn()
        {
            GoalRun run = GoalRun.Start(new[] { Modifier("a", 5000), Modifier("b", -20) }, null, 0, 0);
            Assert.That(run.BonusPercent, Is.EqualTo(GoalModifiers.MaxBonusPercent));
            Assert.That(run.Code, Is.Empty);
            Assert.That(run.HasEnd, Is.False);
        }

        [Test]
        public void TheScoreIsTakenOnceAtTheEndAndPlayGoesOn()
        {
            GoalRun run = Run();
            Assert.That(run.EndMonth, Is.EqualTo(240 + 120));
            Assert.That(run.Record(252, 1200, false), Is.False);
            Assert.That(run.Record(253, 1300, false), Is.False);
            Assert.That(run.Yearly, Is.EquivalentTo(new Dictionary<int, int> { [1991] = 1200 }), "January only");
            Assert.That(run.Finished, Is.False);
            Assert.That(run.Record(361, 4000, true), Is.True, "a skipped month still ends it");
            Assert.That((run.FinalScore, run.FinalCheated), Is.EqualTo((4000, true)));
            Assert.That(run.Record(362, 9000, false), Is.False);
            Assert.That(run.FinalScore, Is.EqualTo(4000), "frozen");
            Assert.That(run.Score, Is.EqualTo(9000), "the monthly one goes on");
        }

        [Test]
        public void AGoalIsSettledOnce()
        {
            var run = new GoalRun();
            Assert.That(run.Settle("p/a:g", true, 12), Is.True);
            Assert.That(run.Settle("p/a:g", false, 13), Is.False);
            Assert.That(run.Settled["p/a:g"].Met, Is.True);
            Assert.That(run.Settle("", true, 1), Is.False);
            Assert.That(run.Settle(new string('x', ChallengeRule.MaxIdLength + 1), true, 1), Is.False);
        }

        [Test]
        public void ASavedRunComesBackAsItWas()
        {
            GoalRun run = Run("island", "frequent_disasters");
            run.Record(252, 777, false);
            run.Record(360, 888, true);
            run.Settle("p/a:g", false, 300);
            run.RememberStyle(6_500, 20_000);
            using var stream = new MemoryStream();
            var o = new BinaryWriter(stream);
            run.Write(o);
            o.Flush();
            stream.Position = 0;
            GoalRun back = GoalRun.Read(new BinaryReader(stream));
            Assert.That(stream.Position, Is.EqualTo(stream.Length), "all of it read");
            Assert.That(back.Modifiers.Select(m => m.Id), Is.EqualTo(new[] { "island", "frequent_disasters" }));
            Assert.That(back.BonusPercent, Is.EqualTo(run.BonusPercent));
            Assert.That(back.LockedBy(GoalModifiers.BridgeFeature).Id, Is.EqualTo("island"));
            Assert.That((back.Code, back.StartMonth, back.EndMonth), Is.EqualTo(("OSQ-1", 240, 360)));
            Assert.That((back.Score, back.Finished, back.FinalScore, back.FinalCheated), Is.EqualTo((888, true, 888, true)));
            Assert.That(back.Yearly, Is.EquivalentTo(run.Yearly));
            Assert.That(back.Settled["p/a:g"].Met, Is.False);
            Assert.That(back.Settled["p/a:g"].Month, Is.EqualTo(300));
            Assert.That((back.StyleKnown, back.WalkabilityBp, back.GreenSpaceBp), Is.EqualTo((true, 6_500, 10_000)));
        }

        [Test]
        public void StyleSharesNotWorkedOutStayUnknownInASave()
        {
            using var stream = new MemoryStream();
            var o = new BinaryWriter(stream);
            Run().Write(o);
            o.Flush();
            stream.Position = 0;
            Assert.That(GoalRun.Read(new BinaryReader(stream)).StyleKnown, Is.False);
        }

        [Test]
        public void ADamagedListIsRefused()
        {
            using var stream = new MemoryStream();
            var o = new BinaryWriter(stream);
            o.Write(100_000);
            o.Flush();
            stream.Position = 0;
            Assert.Throws<InvalidDataException>(() => GoalRun.Read(new BinaryReader(stream)));
        }
    }
}
