using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Places a ground vehicle yard on an airport of parts with its settings in
    /// one go (issue #1417 follow-up, decision AG4): the part as
    /// <see cref="AddAirportPartCommand"/> carries it (its Value the stands it
    /// serves, its Count the charging bays), then its handler, electric share
    /// and fleet share.
    /// </summary>
    public sealed class AddAirportYardCommand : ISimCommand, IGovernedCommand, IValidatedCommand, Core.Notifications.ICommandOutcome
    {
        public readonly AddAirportPartCommand Part;
        public readonly int HandlerId;
        public readonly int ElectricPct;
        public readonly int FleetPct;

        public int Added => Part?.Added ?? 0;
        public string Reason { get; private set; }

        public bool DidSomething => Part?.Added > 0;

        public string Permission => Permissions.TransportFacilities;

        public AddAirportYardCommand(int number, AirportPart yard, YardSetting setting)
        {
            Part = new AddAirportPartCommand(number, yard);
            HandlerId = setting.HandlerId;
            ElectricPct = setting.ElectricPct;
            FleetPct = setting.FleetPct;
        }

        /// <summary>The part it carries is a command of its own: the codec and the simulation check this one only, so it asks the part (issue #1458).</summary>
        public string Validate() => Part == null ? "Part is missing" : Part.Validate();

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (Part.Kind != (int)AirportPartKind.GseYard)
            {
                Reason = Translations.Mark("That is not a vehicle yard.");
                return;
            }

            // Before anything is built or paid for: a yard is not left behind with settings nobody asked for.
            Reason = AirportHandlingEditor.HandlerProblem(entityManager, Part.Number, HandlerId);
            if (Reason != null) return;
            Part.Apply(entityManager, tick);
            Reason = Part.Reason;
            if (Part.Added == 0) return;
            Reason = AirportHandlingEditor.SetYard(entityManager, Part.Number, Part.Added,
                new YardSetting { HandlerId = HandlerId, ElectricPct = ElectricPct, FleetPct = FleetPct });
        }
    }

    /// <summary>A vehicle yard's handler, electric share (percent) and fleet against the standard (percent) (decision AG4).</summary>
    public sealed class SetAirportYardCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;
        public readonly int PartId;
        public readonly int HandlerId;
        public readonly int ElectricPct;
        public readonly int FleetPct;

        public string Reason { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public SetAirportYardCommand(int number, int partId, YardSetting setting)
        {
            Number = number;
            PartId = partId;
            HandlerId = setting.HandlerId;
            ElectricPct = setting.ElectricPct;
            FleetPct = setting.FleetPct;
        }

        public void Apply(EntityManager entityManager, ulong tick) =>
            Reason = AirportHandlingEditor.SetYard(entityManager, Number, PartId,
                new YardSetting { HandlerId = HandlerId, ElectricPct = ElectricPct, FleetPct = FleetPct });
    }

    /// <summary>
    /// Licenses a ground handler at an airport of parts (decision AC7): a
    /// licensed handler (1) pays the city a share of its fees; an airline
    /// handling itself (2) pays the same. Its colour (0xRRGGBB) paints its
    /// vehicles.
    /// </summary>
    public sealed class AddAirportHandlerCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly int Number;
        public readonly int Kind;
        public readonly string Name;
        public readonly uint Colour;

        /// <summary>The new handler's id, 0 when refused.</summary>
        public int Added { get; private set; }
        public string Reason { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public AddAirportHandlerCommand(int number, HandlerKind kind, string name, uint colour)
        {
            Number = number;
            Kind = (int)kind;
            Name = name ?? string.Empty;
            Colour = colour;
        }

        public string Validate() => AirCommandLimits.Name("Name", Name);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (Kind < (int)HandlerKind.Licensed || Kind > (int)HandlerKind.SelfHandling)
            {
                // TRANSLATORS: refusal when a command names a kind of ground handler that does not exist.
                Reason = Translations.Mark("Unknown kind of handler.");
                return;
            }

            Reason = AirportHandlingEditor.AddHandler(entityManager, Number, (HandlerKind)Kind, Name, Colour, out int id);
            Added = id;
        }
    }

    /// <summary>Withdraws a ground handler's licence (decision AC7): its yards go to the airport company.</summary>
    public sealed class RemoveAirportHandlerCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;
        public readonly int HandlerId;

        public string Reason { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public RemoveAirportHandlerCommand(int number, int handlerId)
        {
            Number = number;
            HandlerId = handlerId;
        }

        public void Apply(EntityManager entityManager, ulong tick) => Reason = AirportHandlingEditor.RemoveHandler(entityManager, Number, HandlerId);
    }

    /// <summary>A ground handler's colour (0xRRGGBB): its vehicles' livery (#1432).</summary>
    public sealed class SetAirportHandlerColourCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;
        public readonly int HandlerId;
        public readonly uint Colour;

        public string Reason { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public SetAirportHandlerColourCommand(int number, int handlerId, uint colour)
        {
            Number = number;
            HandlerId = handlerId;
            Colour = colour;
        }

        public void Apply(EntityManager entityManager, ulong tick) => Reason = AirportHandlingEditor.SetHandlerColour(entityManager, Number, HandlerId, Colour);
    }
}
