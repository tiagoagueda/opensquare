namespace OpenSquare.Core.Setup
{
    /// <summary>
    /// God mode as the central government (<see cref="Cheats.GodModeGovernment"/>)
    /// where the rules ask for it: the one place that sets its flags, so none
    /// is left behind. They follow the setup of the game being played (issue
    /// #1676): a new game's, the one a save holds as it is read, and nobody's
    /// once the game is left.
    /// </summary>
    public static class GovernmentGodMode
    {
        /// <summary>The player also acts as the central government in the game being played.</summary>
        public static bool On { get; private set; }

        /// <summary>Takes god mode from a game's setup; null (no game): off.</summary>
        public static void Follow(GameSetup setup) => Set(setup != null && setup.Has(Cheats.GodModeGovernment));

        public static void Set(bool on)
        {
            On = on;
            People.SocialHousingRules.GodMode = on;
            Services.ServiceOwnership.GodMode = on;
            Economy.MunicipalBudget.GodMode = on; // the state's taxes (issue #329)
            Transport.TransportRules.GodMode = on; // the state's rail depots and stations (issue #619)
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Set(false);
    }
}
