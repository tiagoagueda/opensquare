using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>The cheats of issue #894 that need the game's commands, saves or terrain: console tools that mark a game, free earthworks.</summary>
    public class CheatToolsTests
    {
        GameSetup m_Prior;

        [SetUp]
        public void SetUp()
        {
            m_Prior = GameSetup.Current;
            GameSetup.Current = new GameSetup();
        }

        [TearDown]
        public void TearDown() => GameSetup.Current = m_Prior;

        [Test]
        public void AConsoleToolGivenByAPlayerMarksTheGameButTheCityImportAndTheRulesDoNot()
        {
            int player = GovernanceActors.LocalPlayer;
            Assert.That(CommandPermissions.UsesConsoleTool(new AdvanceCalendarCommand(1000), player), Is.True);
            Assert.That(CommandPermissions.UsesConsoleTool(new AddMoneyCommand(100), player), Is.True);
            Assert.That(CommandPermissions.UsesConsoleTool(new SetWeatherCommand(Core.Sky.WeatherOverride.Clear, 6), player), Is.True);
            Assert.That(CommandPermissions.UsesConsoleTool(new AdvanceCalendarCommand(1000), GovernanceActors.Rules), Is.False, "the rules are not a player");
            Assert.That(CommandPermissions.UsesConsoleTool(new SetConstructionSpeedCommand(Core.Setup.ConstructionSpeed.Fast), player), Is.False, "an ordinary command");
        }

        [Test]
        public void SettlingPeopleAndStubHomesNeedTheFillCheatOrTheHost()
        {
            Assert.That(CommandPermissions.ChangesRules["SettleHouseholdsCommand"], Is.EqualTo(Cheats.FillBuildings));
            Assert.That(CommandPermissions.ChangesRules["AddStubHomesAndJobsCommand"], Is.EqualTo(Cheats.FillBuildings));
            Assert.That(CommandPermissions.Ungoverned, Has.Member("AddMoneyCommand"));
            Assert.That(CommandPermissions.ChangesRules.ContainsKey("AddMoneyCommand"), Is.True);
        }

        [Test]
        public void SwitchingEditorPricingMarksTheCityBothWays()
        {
            bool editor = Core.GameSession.IsScenarioEditor;
            using var world = new World("Editor pricing test");
            try
            {
                foreach (bool to in new[] { true, false })
                {
                    GameSetup.Current = new GameSetup();
                    Core.GameSession.IsScenarioEditor = !to;
                    new SwitchEditorPricingCommand(to).Apply(world.EntityManager, 0);
                    Assert.That(Core.GameSession.IsScenarioEditor, Is.EqualTo(to));
                    Assert.That(GameSetup.Current.UsedScenarioEditor, Is.True, "the city is marked (issue #1809)");
                    Assert.That(GameSetup.Current.UsedConsoleTools, Is.False, "but not as cheated");
                    Assert.That(Scripting.ScoreSystem.Marked(GameSetup.Current), Is.False, "so its score still counts");
                    Assert.That(GameSetup.Current.TurnsOffAchievements, Is.True, "its achievements do not");
                    Assert.That(Scripting.GameAchievements.Blocked & Core.Achievements.AchievementBlock.Console, Is.EqualTo(Core.Achievements.AchievementBlock.Console));
                }

                Assert.That(CommandPermissions.Ungoverned, Has.Member(nameof(SwitchEditorPricingCommand)));
                Assert.That(CommandPermissions.ChangesRules.ContainsKey(nameof(SwitchEditorPricingCommand)), Is.True, "the host's to give");
                Core.GameSession.IsScenarioEditor = false;
                Assert.That(CommandPermissions.UsesConsoleTool(new SwitchEditorPricingCommand(true), GovernanceActors.LocalPlayer), Is.False);
            }
            finally
            {
                Core.GameSession.IsScenarioEditor = editor;
            }
        }

        [Test]
        public void NoAchievementCountsInTheEditorBeforeAnythingMarksTheCity()
        {
            bool editor = Core.GameSession.IsScenarioEditor;
            try
            {
                Core.GameSession.IsScenarioEditor = true; // as the menu's Scenario editor and -oseditor open it
                Assert.That(Scripting.GameAchievements.Blocked & Core.Achievements.AchievementBlock.Console, Is.EqualTo(Core.Achievements.AchievementBlock.Console));
                Assert.That(GameSetup.Current.UsedScenarioEditor, Is.False);

                Core.GameSession.IsScenarioEditor = false; // a scenario made there, played
                Assert.That(Scripting.GameAchievements.Blocked & Core.Achievements.AchievementBlock.Console, Is.EqualTo(Core.Achievements.AchievementBlock.None));
            }
            finally
            {
                Core.GameSession.IsScenarioEditor = editor;
            }
        }

        [Test]
        public void TheEditorMarkIsSavedAndAnOlderSaveHasItOnlyInTheEditor()
        {
            bool editor = Core.GameSession.IsScenarioEditor;
            using var world = new World("Editor mark test");
            try
            {
                var sections = new SaveSection[] { new GameSaveSection() };
                foreach (bool inEditor in new[] { false, true })
                {
                    Core.GameSession.IsScenarioEditor = inEditor;
                    GameSetup.Current = new GameSetup { UsedScenarioEditor = true };
                    List<SaveChunk> chunks = WorldSaver.Capture(world.EntityManager, sections, new List<string>());
                    GameSetup.Current = new GameSetup();
                    WorldSaver.Restore(world.EntityManager, chunks, sections, new List<string>());
                    Assert.That(GameSetup.Current.UsedScenarioEditor, Is.True);
                    Assert.That(GameSetup.Current.UsedConsoleTools, Is.False);

                    // Version 9 ended before the mark, its last byte.
                    int at = chunks.FindIndex(c => c.Id == sections[0].Id);
                    byte[] old = new byte[chunks[at].Data.Length - 1];
                    System.Array.Copy(chunks[at].Data, old, old.Length);
                    chunks[at] = new SaveChunk(chunks[at].Id, 9, old);
                    WorldSaver.Restore(world.EntityManager, chunks, sections, new List<string>());
                    Assert.That(GameSetup.Current.UsedScenarioEditor, Is.EqualTo(inEditor));
                }
            }
            finally
            {
                Core.GameSession.IsScenarioEditor = editor;
            }
        }

        [Test]
        public void TheConsoleToolMarkIsSavedAndOlderSavesHaveNone()
        {
            using var world = new World("Console tools test");
            GameSetup.Current = new GameSetup { UsedConsoleTools = true };
            var sections = new SaveSection[] { new GameSaveSection() };
            List<SaveChunk> chunks = WorldSaver.Capture(world.EntityManager, sections, new List<string>());
            GameSetup.Current = new GameSetup();
            WorldSaver.Restore(world.EntityManager, chunks, sections, new List<string>());
            Assert.That(GameSetup.Current.UsedConsoleTools, Is.True);

            // Version 8 ended before the flag, the last byte but one (version 10's editor mark, #1809).
            int at = chunks.FindIndex(c => c.Id == sections[0].Id);
            SaveChunk game = chunks[at];
            byte[] old = new byte[game.Data.Length - 2];
            System.Array.Copy(game.Data, old, old.Length);
            var older = new List<SaveChunk>(chunks);
            older[at] = new SaveChunk(game.Id, 8, old);
            WorldSaver.Restore(world.EntityManager, older, sections, new List<string>());
            Assert.That(GameSetup.Current.UsedConsoleTools, Is.False);
        }

        [Test]
        public void FreeEarthworksCostNothing()
        {
            Assert.That(Terraformer.Price(1000, TerraformContext.Game), Is.GreaterThan(0.0));
            GameSetup.Current.Cheats = Cheats.FreeTerraform;
            Assert.That(Terraformer.Price(1000, TerraformContext.Game), Is.EqualTo(0.0));
        }
    }
}
