using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>God mode's flags follow a game's setup, all together (issue #1676). Pure: runs in .NET too.</summary>
    public class GovernmentGodModeTests
    {
        [SetUp]
        public void Off() => GovernmentGodMode.Set(false);

        [TearDown]
        public void OffAgain() => GovernmentGodMode.Set(false);

        static bool[] Flags => new[]
        {
            GovernmentGodMode.On, SocialHousingRules.GodMode, ServiceOwnership.GodMode, MunicipalBudget.GodMode, TransportRules.GodMode,
        };

        [TestCase(Cheats.GodModeGovernment, true)]
        [TestCase(Cheats.GodModeGovernment | Cheats.UnlimitedMoney, true)]
        [TestCase(Cheats.GodModeDisasters, false)]
        [TestCase(Cheats.None, false)]
        public void EveryFlagFollowsTheSetup(Cheats cheats, bool on)
        {
            GovernmentGodMode.Follow(new GameSetup { Cheats = cheats });
            Assert.That(Flags, Is.All.EqualTo(on));
        }

        [Test]
        public void TheNextGameDoesNotKeepIt()
        {
            GovernmentGodMode.Follow(new GameSetup { Cheats = Cheats.GodModeGovernment });
            GovernmentGodMode.Follow(new GameSetup());
            Assert.That(Flags, Is.All.False);
        }

        [Test]
        public void LeavingTheGameClearsEveryFlag()
        {
            GovernmentGodMode.Follow(new GameSetup { Cheats = Cheats.GodModeGovernment });
            GovernmentGodMode.Follow(null);
            Assert.That(Flags, Is.All.False);
        }
    }
}
