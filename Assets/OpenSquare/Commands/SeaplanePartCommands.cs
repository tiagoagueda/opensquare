using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Builds one part of a seaplane base (issue #1437): a waterlane, a taxi channel, a turning
    /// basin, a berth, a ramp, a fuel dock, or a terminal, hangar, windsock, AFIS unit or tower.
    /// It joins base <see cref="Number"/>, or with 0 the base near it; a waterlane near none
    /// starts a new base for <see cref="Design"/>. The municipality pays its price. Refused, with
    /// <see cref="Reason"/>, where the city cannot afford it or the checks refuse the part.
    /// </summary>
    public sealed class AddSeaplanePartCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly int Number;
        public readonly int Kind;
        public readonly float2[] Points;
        public readonly int Value;
        public readonly int Count;
        public readonly float HeadingDeg;
        public readonly float WidthM;
        public readonly string Design;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>The part's id in base <see cref="Base"/> once built, 0 when refused.</summary>
        public int Added { get; private set; }
        public int Base { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>Its first point once built, by which undo finds it again; empty when refused.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public string Permission => Permissions.TransportFacilities;

        public AddSeaplanePartCommand(int number, AirportPart part, string design)
            : this(number, part, design, GameSession.IsScenarioEditor)
        {
        }

        public AddSeaplanePartCommand(int number, AirportPart part, string design, bool editor)
        {
            Number = number;
            Kind = (int)part.Kind;
            Points = new float2[part.Points.Count];
            for (int i = 0; i < Points.Length; i++) Points[i] = new float2(part.Points[i].x, part.Points[i].z);
            Value = part.Value;
            Count = part.Count;
            HeadingDeg = part.HeadingDeg;
            WidthM = part.WidthM;
            Design = design ?? string.Empty;
            Editor = editor;
        }

        /// <summary>The part the command carries.</summary>
        public AirportPart Part()
        {
            var p = new AirportPart { Kind = (AirportPartKind)Kind, Value = Value, Count = Count, HeadingDeg = HeadingDeg, WidthM = WidthM };
            if (Points != null) foreach (float2 q in Points) p.Points.Add((q.x, q.y));
            return p;
        }

        public string Validate()
        {
            string problem = CommandLimits.First(
                CommandLimits.Range("Number", Number, 0, int.MaxValue),
                CommandLimits.Range("Kind", Kind, 0, byte.MaxValue),
                CommandLimits.Count("Points", Points, SeaplaneParts.MaxCorners, nullable: false),
                CommandLimits.Range("Value", Value, 0, AirCommandLimits.MaxValue),
                CommandLimits.Range("Count", Count, 0, AirCommandLimits.MaxValue),
                AirCommandLimits.Heading(HeadingDeg),
                AirCommandLimits.Length("Width", WidthM),
                AirCommandLimits.Name("Design", Design));
            if (problem != null) return problem;
            foreach (float2 p in Points)
            {
                problem = AirCommandLimits.At("Points", p);
                if (problem != null) return problem;
            }

            return SeaplaneParts.Problem(Part());
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            AirportPart part = Part();
            if (SeaplaneParts.Problem(part) != null)
            {
                Reason = Translations.Mark("There is no such part.");
                return;
            }

            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (!Editor && budget != null && !budget.CanAfford(SeaplanePartCatalog.PriceCents(part)))
            {
                Reason = Translations.Mark("The city cannot afford it.");
                return;
            }

            SeaplaneBase b = SeaplaneSystem.AddPart(entityManager, part, Number, Design, Editor, out int id, out string reason, out long cost);
            Reason = reason;
            if (b == null) return;
            Added = id;
            Base = b.Id;
            CostCents = cost;
            UndoPoints = new[] { new float3(part.At.x, 0f, part.At.z) };
            if (cost > 0) budget?.Pay("construction:transport", cost);
        }
    }

    /// <summary>Takes one part of a seaplane base down; the base goes with its last part. Permission: removing transport.</summary>
    public sealed class RemoveSeaplanePartCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;
        public readonly int PartId;

        public bool Removed { get; private set; }

        public string Permission => Permissions.TransportRemove;

        public RemoveSeaplanePartCommand(int number, int partId)
        {
            Number = number;
            PartId = partId;
        }

        public void Apply(EntityManager entityManager, ulong tick) => Removed = SeaplaneSystem.RemovePart(entityManager.World, Number, PartId);
    }

    /// <summary>
    /// Changes a seaplane base (issue #1437): its name (cleaned like a street's), whether it is lit
    /// for flights at night, and the aircraft it is designed for (what its checks go by).
    /// </summary>
    public sealed class SetSeaplaneBaseCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly int Number;
        public readonly string Name;
        public readonly bool Night;
        public readonly string Design;

        public bool Done { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public SetSeaplaneBaseCommand(int number, string name, bool night, string design)
        {
            Number = number;
            Name = Core.Roads.StreetNames.Clean(name);
            Night = night;
            Design = design ?? string.Empty;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Number", Number, 1, int.MaxValue),
            AirCommandLimits.Name("Name", Name),
            Name == Core.Roads.StreetNames.Clean(Name) ? null : "Name has characters a base's name may not",
            AirCommandLimits.Name("Design", Design));

        public void Apply(EntityManager entityManager, ulong tick)
        {
            SeaplaneBook book = SeaplaneSystem.Of(entityManager.World)?.Book;
            SeaplaneBase b = book?.Find(Number);
            if (b == null) return;
            b.Name = Name;
            b.NightOps = Night;
            b.DesignAircraft = Design;
            book.Touch();
            Done = true;
        }
    }

    /// <summary>Sets a seaplane line's colour (0xRRGGBB; 0 for its number's), by number (issue #1437). Permission <c>transport.lines</c>.</summary>
    public sealed class SetSeaplaneLineColourCommand : ISimCommand, IValidatedCommand
    {
        public readonly int Number;
        public readonly int Colour;

        public bool Done { get; private set; }

        public SetSeaplaneLineColourCommand(int number, int colour)
        {
            Number = number;
            Colour = colour;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Number", Number, 1, int.MaxValue),
            CommandLimits.Range("Colour", Colour, 0, 0xFFFFFF));

        public void Apply(EntityManager entityManager, ulong tick) => Done = SeaplaneSystem.Of(entityManager.World)?.Lines.SetColour(Number, Colour) ?? false;
    }

    /// <summary>
    /// Undo of a ready-made seaplane base, of a part drawn at one and of a line (issue #1437): the
    /// one built then (<see cref="SeaplaneBook.Builds"/>) where it stands, its price given back in
    /// full. A base some line flies from, or the waterlane of one, is refused: remove the line first.
    /// </summary>
    sealed class SeaplaneUndo : IUndoKind
    {
        public UndoKind Kind { get; }

        public SeaplaneUndo(UndoKind kind)
        {
            Kind = kind;
        }

        SeaplaneBuildKind Built => Kind == UndoKind.SeaplaneBase ? SeaplaneBuildKind.Base : Kind == UndoKind.SeaplanePart ? SeaplaneBuildKind.Part : SeaplaneBuildKind.Line;

        public UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now)
        {
            float3[] at = null;
            long cost = 0;
            switch (command)
            {
                case PlaceSeaplaneBaseCommand place when Kind == UndoKind.SeaplaneBase && place.Placed != 0:
                    at = place.UndoPoints;
                    cost = place.CostCents;
                    break;
                case AddSeaplanePartCommand part when Kind == UndoKind.SeaplanePart && part.Added != 0:
                    at = part.UndoPoints;
                    cost = part.CostCents;
                    break;
                case AddSeaplaneLineCommand line when Kind == UndoKind.SeaplaneLine && line.Number != 0:
                    at = line.UndoPoints;
                    break;
            }

            return at == null || at.Length == 0 ? null : new UndoEntry<UndoBuildCommand>(Kind, 1, now, cost, UndoBuildCommand.ForPlaces(Kind, builtMs, builtTick, at));
        }

        /// <summary>The build the undo names, if what it built still stands there.</summary>
        bool Find(SeaplaneSystem system, UndoBuildCommand undo, out SeaplaneBuild built)
        {
            built = default;
            bool any = false;
            if (system == null || undo.Points == null || undo.Points.Length != (Kind == UndoKind.SeaplaneLine ? 2 : 1)) return false;
            foreach (SeaplaneBuild s in system.Book.Builds)
            {
                if (s.Kind != Built || !BuildRecords.Undoable(s.CalendarMs, undo.BuiltMs)) continue;
                if (Kind == UndoKind.SeaplaneLine)
                {
                    SeaplaneLine line = system.Lines.Line(s.Number);
                    SeaplaneBase a = line == null ? null : system.Book.Find(line.FromBase), b = line == null ? null : system.Book.Find(line.ToBase);
                    if (a == null || b == null) continue;
                    // Several lines may open in one paused moment: the one between these bases, or, as a base's middle moves when berths are added, the last.
                    float3 from = AddSeaplaneLineCommand.Middle(a), to = AddSeaplaneLineCommand.Middle(b);
                    built = s;
                    any = true;
                    if (BuildRecords.SameEnds(from.x, from.z, to.x, to.z, undo.Points[0].x, undo.Points[0].z, undo.Points[1].x, undo.Points[1].z)) return true;
                    continue;
                }
                else
                {
                    SeaplaneBase b = system.Book.Find(s.Number);
                    AirportPart part = Kind == UndoKind.SeaplanePart ? b?.Plan.Find(s.PartId) : null;
                    if (b == null || (Kind == UndoKind.SeaplanePart && (part == null || !BuildRecords.Near(part.At.x, part.At.z, undo.Points[0].x, undo.Points[0].z)))) continue;
                }

                built = s;
                return true;
            }

            return any;
        }

        static bool LinesUse(SeaplaneSystem system, int number)
        {
            foreach (SeaplaneLine l in system.Lines.Lines)
            {
                if (l.FromBase == number || l.ToBase == number) return true;
            }

            return false;
        }

        public IEnumerable<string> PermissionsIn(UndoBuildCommand undo, EntityManager em)
        {
            yield return Kind == UndoKind.SeaplaneLine ? Permissions.TransportLines : Permissions.TransportRemove;
        }

        public IEnumerable<float2> PlacesIn(UndoBuildCommand undo, EntityManager em) => NetworkUndo.Places(undo);

        public UndoOutcome Apply(UndoBuildCommand undo, EntityManager em)
        {
            SeaplaneSystem system = SeaplaneSystem.Of(em.World);
            if (!Find(system, undo, out SeaplaneBuild built)) return default;
            if (Kind == UndoKind.SeaplaneLine)
            {
                system.Lines.Remove(built.Number);
            }
            else
            {
                SeaplaneBase b = system.Book.Find(built.Number);
                bool needed = Kind == UndoKind.SeaplaneBase || b.Plan.Find(built.PartId).Kind == AirportPartKind.Waterlane;
                if (needed && LinesUse(system, built.Number)) return UndoOutcome.Refused(Translations.Mark("A line uses it now: remove the line first."));
                if (Kind == UndoKind.SeaplaneBase) SeaplaneSystem.RemoveBase(em.World, built.Number);
                else SeaplaneSystem.RemovePart(em.World, built.Number, built.PartId);
            }

            system.Book.Forget(built);
            long refund = BuildRecords.Refund(built.PaidCents, undo.Editor);
            if (refund > 0) EconomySession.Current?.Budget?.Receive("refund:transport", refund);
            return new UndoOutcome(1, refund);
        }
    }
}
