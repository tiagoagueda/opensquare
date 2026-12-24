using OpenSquare.Core.Air;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Takes an airport's jet fuel supply by road (a tanker drivers' strike) or by
    /// pipeline (a break) down for some days from today, as if it had happened by
    /// itself, or ends the disruption with 0 days (issue #1440,
    /// <see cref="AirportFuelSystem.Disrupt"/>). A scenario's or the console's event, like
    /// a fire in a tunnel: needs no office.
    /// </summary>
    public sealed class DisruptAirportFuelCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The longest disruption, days.</summary>
        public const int MaxDays = 365;

        public readonly int Number;

        /// <summary><see cref="FuelReceiptMode"/>: pipeline or road.</summary>
        public readonly int Mode;

        public readonly int Days;

        public bool Applied { get; private set; }

        /// <summary>Why the command did nothing, in English for the UI to translate; null when applied.</summary>
        public string Reason { get; private set; }

        public DisruptAirportFuelCommand(int number, FuelReceiptMode mode, int days)
        {
            Number = number;
            Mode = (int)mode;
            Days = days;
        }

        public string Validate() => CommandLimits.First(
            Mode == (int)FuelReceiptMode.Pipeline || Mode == (int)FuelReceiptMode.Road ? null : "Mode is neither the pipeline nor the road",
            CommandLimits.Range("Days", Days, 0, MaxDays));

        public void Apply(EntityManager em, ulong tick)
        {
            Reason = AirportFuelSystem.Disrupt(em, Number, (FuelReceiptMode)Mode, Days);
            Applied = Reason == null;
        }
    }
}
