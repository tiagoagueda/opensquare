using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Calendar
{
    /// <summary>
    /// How many of the trips people plan are made on the streets as agents
    /// (#816): fewer on a weaker machine. It multiplies the pace's sampling
    /// (<see cref="TripSampling.SampleEvery(CalendarPace, SimulationDetail)"/>),
    /// and every trip made stands for the ones left out in the figures, as
    /// at the faster paces. It changes what the simulation does, so it is the
    /// game's (saved with the clock, changed only by a command, the host's in
    /// a shared game), never a setting of one machine.
    /// </summary>
    public enum SimulationDetail : byte
    {
        /// <summary>Every trip the pace samples is made: the game's default, and older saves.</summary>
        Full = 0,

        /// <summary>One in two of them.</summary>
        Reduced = 1,

        /// <summary>One in four of them.</summary>
        Light = 2,
    }

    /// <summary>The rules and words of <see cref="SimulationDetail"/>, Unity-free.</summary>
    public static class SimulationDetails
    {
        /// <summary>Every setting, in the order the menu shows them.</summary>
        public static readonly SimulationDetail[] All = { SimulationDetail.Full, SimulationDetail.Reduced, SimulationDetail.Light };

        public static bool IsValid(SimulationDetail detail) => detail <= SimulationDetail.Light;

        /// <summary>One trip in this many of those the pace samples is made: 1, 2 or 4.</summary>
        public static int TripFactor(SimulationDetail detail) => detail switch
        {
            SimulationDetail.Reduced => 2,
            SimulationDetail.Light => 4,
            _ => 1,
        };

        /// <summary>
        /// The residents a city may have at this setting and still keep its
        /// agents within the 20,000 at full detail docs/PERFORMANCE.md
        /// allows, on a machine near the minimum: design figures, not yet
        /// measured. Full detail fits half the reference machine's 250,000;
        /// each step halves the agents, so it fits twice as many.
        /// </summary>
        public static int ResidentsUpTo(SimulationDetail detail) => 125_000 * TripFactor(detail);

        /// <summary>The setting's name, as the menu shows it (English; translated where it is shown).</summary>
        public static string English(SimulationDetail detail) => detail switch
        {
            // TRANSLATORS: Simulation detail in the pause menu, a button: fewer people's trips made on the streets, for a weaker computer.
            SimulationDetail.Reduced => Translations.Mark("Reduced"),
            // TRANSLATORS: Simulation detail in the pause menu, a button: the fewest people's trips made on the streets, for a weak computer.
            SimulationDetail.Light => Translations.Mark("Light"),
            // TRANSLATORS: Simulation detail in the pause menu, a button: every trip made on the streets (the default).
            _ => Translations.Mark("Full"),
        };

        /// <summary>What the setting does and the city it suits, for its mouse-over.</summary>
        public static string Explain(SimulationDetail detail)
        {
            string residents = DisplayUnits.Count(ResidentsUpTo(detail));
            return detail == SimulationDetail.Full
                // TRANSLATORS: Mouse-over of the Full simulation detail button in the pause menu. {0} is a number of residents.
                ? Translations.T("Every trip the pace sends out is made on the streets. Suits cities of up to about {0} residents on a modest computer.", residents)
                // TRANSLATORS: Mouse-over of the Reduced or Light simulation detail button in the pause menu. {0} is 2 or 4 (one trip in that many), {1} a number of residents.
                : Translations.T("One in {0} of the trips the pace sends out is made on the streets, and stands for {0} in the figures. Suits cities of up to about {1} residents on a modest computer.", TripFactor(detail), residents);
        }
    }
}
