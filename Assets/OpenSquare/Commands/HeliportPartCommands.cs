using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Adds one part to a heliport (issue #1444, <see cref="HeliportEditor.AddPart"/>): a pad with
    /// <see cref="Paths"/> approach paths (with neither a heliport nor an airport named it starts a new
    /// heliport), another path, a stand, a charger or the fire cover, to heliport
    /// <see cref="Heliport"/> or to the plan of airport <see cref="Airport"/>. Its numbers are those
    /// of <see cref="AirportPart"/>: <see cref="SizeM"/> the design helicopter's length, <see cref="HeightM"/> a
    /// pad's height, value and count its kind's own. The municipality pays its price and that of
    /// what comes with it. Refused with <see cref="Reason"/>.
    /// </summary>
    public sealed class AddHeliportPartCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly int Heliport;
        public readonly int Airport;
        public readonly int Kind;
        public readonly float2 At;
        public readonly float HeadingDeg;
        public readonly float SizeM, HeightM;
        public readonly int Value;
        public readonly int Count;
        public readonly int Paths;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>The new part's id, 0 when refused, and the heliport it is in (0: an airport's).</summary>
        public int Added { get; private set; }
        public int InHeliport { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public AddHeliportPartCommand(int heliport, int airport, AirportPart part, int paths)
            : this(heliport, airport, part, paths, GameSession.IsScenarioEditor)
        {
        }

        public AddHeliportPartCommand(int heliport, int airport, AirportPart part, int paths, bool editor)
        {
            Heliport = heliport;
            Airport = airport;
            Kind = (int)part.Kind;
            At = new float2(part.At.x, part.At.z);
            HeadingDeg = part.HeadingDeg;
            SizeM = part.SizeX;
            HeightM = part.SizeZ;
            Value = part.Value;
            Count = part.Count;
            Paths = paths;
            Editor = editor;
        }

        /// <summary>The part the command carries.</summary>
        public AirportPart Part()
        {
            var p = new AirportPart { Kind = (AirportPartKind)Kind, HeadingDeg = HeadingDeg, SizeX = SizeM, SizeZ = HeightM, Value = Value, Count = Count };
            p.Points.Add((At.x, At.y));
            return p;
        }

        public string Validate()
        {
            string problem = CommandLimits.First(
                CommandLimits.Range("Heliport", Heliport, 0, int.MaxValue),
                CommandLimits.Range("Airport", Airport, 0, int.MaxValue),
                CommandLimits.Range("Kind", Kind, 0, byte.MaxValue),
                AirCommandLimits.At("Point", At),
                AirCommandLimits.Heading(HeadingDeg),
                CommandLimits.Range("Paths", Paths, 0, HeliportDesign.MaxPaths));
            return problem ?? HeliportParts.Problem(Part());
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            AirportPart part = Part();
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (!Editor && budget != null)
            {
                long estimate = 0;
                foreach (AirportPart p in HeliportParts.Add(new AirportPlan(), part, Paths)) estimate += p.CostCents;
                if (estimate > 0 && !budget.CanAfford(estimate))
                {
                    Reason = Translations.Mark("The city cannot afford it.");
                    return;
                }
            }

            Added = HeliportEditor.AddPart(entityManager, Heliport, Airport, part, Paths, Editor, out int heliport, out string reason, out long cost);
            Reason = reason;
            if (Added == 0) return;
            InHeliport = heliport;
            CostCents = cost;
            if (cost > 0) budget?.Pay("construction:transport", cost);
        }
    }

    /// <summary>
    /// Takes one part out of a heliport, or of an airport's plan (issue #1444, <see cref="HeliportEditor.RemovePart"/>):
    /// a pad's approach paths go with it, and a heliport goes with its last pad. Refused, with
    /// <see cref="Reason"/>, when what is left may not stand without it (a roof pad's fire cover).
    /// </summary>
    public sealed class RemoveHeliportPartCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly int Heliport;
        public readonly int Airport;
        public readonly int PartId;

        public bool Removed { get; private set; }
        public string Reason { get; private set; }

        public string Permission => Permissions.TransportRemove;

        public RemoveHeliportPartCommand(int heliport, int airport, int partId)
        {
            Heliport = heliport;
            Airport = airport;
            PartId = partId;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Heliport", Heliport, 0, int.MaxValue),
            CommandLimits.Range("Airport", Airport, 0, int.MaxValue),
            CommandLimits.Range("PartId", PartId, 1, int.MaxValue));

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Removed = HeliportEditor.RemovePart(entityManager, Heliport, Airport, PartId, out string reason);
            Reason = reason;
        }
    }
}
