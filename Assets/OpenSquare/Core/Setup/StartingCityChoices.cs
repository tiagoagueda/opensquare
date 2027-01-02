using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;

namespace OpenSquare.Core.Setup
{
    /// <summary>
    /// A new game from a scenario's town gets what a new map gets (issue #2105). The town comes as a saved city, and
    /// some of the author's cheats are kept in its saved state; here the new game's take their place. The other
    /// cheats are read from <see cref="GameSetup.Current"/> while the game runs. A saved game the player loads never
    /// comes here: it keeps what it was saved with.
    /// </summary>
    public static class StartingCityChoices
    {
        /// <summary>
        /// Applies <paramref name="setup"/>'s cheats to the town just restored: the budget's unlimited money and the
        /// government's offices. Call before the first tick. <paramref name="godModePlayer"/> takes the state's head
        /// office in god mode; <paramref name="mayor"/> takes the town's with the cheat for it.
        /// </summary>
        public static void Apply(GameSetup setup, GovernanceDefinition governance, int godModePlayer, int mayor)
        {
            MunicipalBudget budget = EconomySession.Current?.HomeBudget;
            if (budget != null)
            {
                budget.UnlimitedMoney = setup.Has(Cheats.UnlimitedMoney);
            }

            GovernanceSession.PrepareStartingCity(
                governance,
                setup.Has(Cheats.GodModeGovernment) ? godModePlayer : (int?)null,
                setup.Has(Cheats.TakeMunicipalityWithoutElection) && GovernanceActors.IsHuman(mayor) ? mayor : (int?)null);
        }
    }
}
