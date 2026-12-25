using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transport;
using OpenSquare.Scripting;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>
    /// God mode as the central government after a save is read (issue #1676): the save's own setup says so,
    /// whatever the game before it had. How the flags follow a setup is in GovernmentGodModeTests (Unity-free).
    /// </summary>
    public class GodModeSaveTests
    {
        static readonly SaveSection[] Sections = { new GameSaveSection() };

        GameSetup m_Prior;

        [SetUp]
        public void SetUp()
        {
            m_Prior = GameSetup.Current;
            Rules.SetGodMode(false);
        }

        [TearDown]
        public void TearDown()
        {
            GameSetup.Current = m_Prior;
            Rules.SetGodMode(false);
        }

        static bool[] Flags => new[]
        {
            Rules.GodMode, SocialHousingRules.GodMode, ServiceOwnership.GodMode, MunicipalBudget.GodMode, TransportRules.GodMode,
        };

        static List<SaveChunk> SaveOf(Cheats cheats)
        {
            using var world = new World("God mode save");
            GameSetup.Current = new GameSetup { Cheats = cheats };
            return WorldSaver.Capture(world.EntityManager, Sections, new List<string>());
        }

        /// <summary>Plays a game with the cheats, then reads the save over it.</summary>
        static void OpenAfter(Cheats before, List<SaveChunk> save)
        {
            GameSetup.Current = new GameSetup { Cheats = before };
            GovernmentGodMode.Follow(GameSetup.Current);
            using var world = new World("God mode load");
            WorldSaver.Restore(world.EntityManager, save, Sections, new List<string>());
        }

        [Test]
        public void AGodModeSaveKeepsItAfterLoading()
        {
            OpenAfter(Cheats.None, SaveOf(Cheats.GodModeGovernment));
            Assert.That(Flags, Is.All.True);
        }

        [Test]
        public void AnOrdinarySaveAfterAGodModeGameDoesNotHaveIt()
        {
            OpenAfter(Cheats.GodModeGovernment, SaveOf(Cheats.UnlimitedMoney));
            Assert.That(Flags, Is.All.False);
            Assert.That(GameSetup.Current.Cheats, Is.EqualTo(Cheats.UnlimitedMoney));
        }

        [Test]
        public void ASaveWithoutASetupHasNoCheats()
        {
            OpenAfter(Cheats.GodModeGovernment, new List<SaveChunk>());
            Assert.That(Flags, Is.All.False);
            Assert.That(GameSetup.Current.Cheats, Is.EqualTo(Cheats.None), "nor the setup of the game before");
        }

        [Test]
        public void ClearingTheRulesClearsEveryFlag()
        {
            Rules.SetGodMode(true);
            Assert.That(Flags, Is.All.True);
            Rules.Clear();
            Assert.That(Flags, Is.All.False);
        }
    }
}
