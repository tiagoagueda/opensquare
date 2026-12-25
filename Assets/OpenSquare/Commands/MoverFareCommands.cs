using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Where a monorail, ferry, cable car or funicular line's fares are checked (#1554), by its number: as
    /// <see cref="SetLineFareCheckCommand"/> for bus and rail lines. Refused, with <see cref="Reason"/>, for no such line
    /// and past the crew where the vehicles have none.
    /// </summary>
    public sealed class SetMoverFareCheckCommand : ISimCommand, IValidatedCommand
    {
        public readonly NamedLineKind Kind;
        public readonly int Number;
        public readonly StationFare Mode;
        public readonly FareBoarding Boarding;

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public SetMoverFareCheckCommand(NamedLineKind kind, int number, StationFare mode, FareBoarding boarding = FareBoarding.Unset)
        {
            Kind = kind;
            Number = number;
            Mode = mode;
            Boarding = boarding;
        }

        public SetMoverFareCheckCommand(NamedLineKind kind, int number, in LineFareCheck check) : this(kind, number, check.Mode, check.Boarding)
        {
        }

        public string Validate() => CommandLimits.First(
            MoverFares.ModeOf(Kind).HasValue ? null : "Kind is not a monorail, ferry, cable car or funicular",
            Mode > StationFare.Unset && Mode <= StationFare.OnBoard ? null : "Mode is not one the game knows",
            Boarding <= FareBoarding.AllDoors ? null : "Boarding is not one the game knows");

        public void Apply(EntityManager entityManager, ulong tick) =>
            Reason = MoverFares.SetLineFare(entityManager, Kind, Number, new LineFareCheck(Mode, Boarding));
    }
}
