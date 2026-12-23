using System.Collections.Generic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Sets the fares of a car-shuttle line by its number (issue #1414, <see cref="ShuttleFares"/>), or, without
    /// <see cref="Own"/>, gives it back the ruleset's. The line's operator sets them: a company someone plays for its own
    /// lines, the town otherwise. A line the state runs is the state's. See "Car shuttles" in docs/TRANSIT.md.
    /// </summary>
    public sealed class SetShuttleFaresCommand : ISimCommand, IValidatedCommand, IOwnedCommand
    {
        /// <summary>The line's operator (issue #1410): a company's offices price their own shuttles.</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Line(em, Number);

        public readonly int Number;

        /// <summary>Fares of its own; false for the ruleset's (the amounts are then not read).</summary>
        public readonly bool Own;

        /// <summary>Cents a vehicle on ordinary days and in the peak season.</summary>
        public readonly long CarCents, CoachCents, LorryCents, PeakCarCents, PeakCoachCents, PeakLorryCents;

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        /// <summary>Back to the ruleset's fares.</summary>
        public SetShuttleFaresCommand(int number)
        {
            Number = number;
        }

        public SetShuttleFaresCommand(int number, ShuttleFares fares)
        {
            Number = number;
            Own = true;
            CarCents = fares.Car;
            CoachCents = fares.Coach;
            LorryCents = fares.Lorry;
            PeakCarCents = fares.PeakCar;
            PeakCoachCents = fares.PeakCoach;
            PeakLorryCents = fares.PeakLorry;
        }

        public ShuttleFares Fares => new ShuttleFares(CarCents, CoachCents, LorryCents, PeakCarCents, PeakCoachCents, PeakLorryCents);

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("CarCents", CarCents, 0, ShuttleFares.MaxCents),
            CommandLimits.Range("CoachCents", CoachCents, 0, ShuttleFares.MaxCents),
            CommandLimits.Range("LorryCents", LorryCents, 0, ShuttleFares.MaxCents),
            CommandLimits.Range("PeakCarCents", PeakCarCents, 0, ShuttleFares.MaxCents),
            CommandLimits.Range("PeakCoachCents", PeakCoachCents, 0, ShuttleFares.MaxCents),
            CommandLimits.Range("PeakLorryCents", PeakLorryCents, 0, ShuttleFares.MaxCents));

        public void Apply(EntityManager em, ulong tick) =>
            Reason = TransportEditor.StateLineReason(em, Number) ?? CarShuttleSystem.SetFares(em.World, Number, Own ? Fares : (ShuttleFares?)null);
    }
}
