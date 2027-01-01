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
    /// Builds an airport (issue #219, see <see cref="AirportEditor"/>): its
    /// runway's middle, heading and length (whole 60 m pieces within the
    /// type's range), and the side of the runway the terminal stands on
    /// (+1 right of the heading, -1 left). The municipality pays for it.
    /// Refused, with <see cref="Reason"/>, where the city cannot afford it or
    /// the ground or what is built there does not allow it.
    /// </summary>
    public sealed class PlaceAirportCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly string Type;
        public readonly float2 Centre;
        public readonly float HeadingDeg;
        public readonly float LengthM;
        public readonly int Side;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>The airport's number once built, 0 otherwise.</summary>
        public int Placed { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public PlaceAirportCommand(string type, float2 centre, float headingDeg, float lengthM, int side)
            : this(type, centre, headingDeg, lengthM, side, GameSession.IsScenarioEditor)
        {
        }

        public PlaceAirportCommand(string type, float2 centre, float headingDeg, float lengthM, int side, bool editor)
        {
            Type = type;
            Centre = centre;
            HeadingDeg = headingDeg;
            LengthM = lengthM;
            Side = side < 0 ? -1 : 1;
            Editor = editor;
        }

        public string Validate() => AirCommandLimits.Placed(Type, Centre, HeadingDeg, LengthM, Side);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            AirportType type = Airports.Type(Type);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (type != null && !Editor && budget != null)
            {
                long estimate = AirportEditor.CostCents(entityManager, type, Centre, HeadingDeg, LengthM, Side);
                if (estimate > 0 && !budget.CanAfford(estimate))
                {
                    Reason = Translations.Mark("The city cannot afford it.");
                    return;
                }
            }

            Airport airport = AirportEditor.Place(entityManager, type, Centre, HeadingDeg, LengthM, Side, tick, Editor, out string reason, out long cost);
            Reason = reason;
            if (airport == null)
            {
                return;
            }

            Placed = airport.Number;
            CostCents = cost;
            if (cost > 0 && budget != null)
            {
                budget.Pay("construction:transport", cost);
                budget.ReportProject(cost, new ProjectSite(type.Name, Centre.x, Centre.y), ProjectTags.Transport);   // what and where, for its opening (#762)
            }
        }
    }

    /// <summary>Closes the airport whose ground holds a point. Addressed by position so replays do not depend on numbers.</summary>
    public sealed class RemoveAirportCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly float2 Point;
        public readonly float Radius;

        /// <summary>Type id of what was removed, or null.</summary>
        public string Removed { get; private set; }

        public string Permission => Permissions.TransportRemove;

        public RemoveAirportCommand(float2 point, float radius = 0f)
        {
            Point = point;
            Radius = radius;
        }

        public string Validate() => CommandLimits.First(AirCommandLimits.At("Point", Point), AirCommandLimits.Length("Radius", Radius));

        public void Apply(EntityManager entityManager, ulong tick) => Removed = AirportEditor.Remove(entityManager, Point, Radius);
    }

    /// <summary>
    /// Builds a ready-made airport of parts (issue #1415, <see cref="AirportPresets"/>):
    /// its preset, its runway's middle, heading and length, and the side its
    /// buildings stand on. The municipality pays the sum of its parts. Refused,
    /// with <see cref="Reason"/>, where the city cannot afford it or the parts'
    /// checks or the ground do not allow it.
    /// </summary>
    public sealed class PlaceAirportPresetCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly string Preset;
        public readonly float2 Centre;
        public readonly float HeadingDeg;
        public readonly float LengthM;
        public readonly int Side;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Whether ground too steep for it is levelled first, priced as earthworks (issue #1429).</summary>
        public readonly bool Level;

        /// <summary>The airport's number once built, 0 otherwise.</summary>
        public int Placed { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>What levelling the ground took, cents, beside <see cref="CostCents"/>: charged with the other earthworks.</summary>
        public long EarthworksCents { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public PlaceAirportPresetCommand(string preset, float2 centre, float headingDeg, float lengthM, int side)
            : this(preset, centre, headingDeg, lengthM, side, GameSession.IsScenarioEditor)
        {
        }

        public PlaceAirportPresetCommand(string preset, float2 centre, float headingDeg, float lengthM, int side, bool editor, bool level = false)
        {
            Level = level;
            Preset = preset;
            Centre = centre;
            HeadingDeg = headingDeg;
            LengthM = lengthM;
            Side = side < 0 ? -1 : 1;
            Editor = editor;
        }

        public string Validate() => AirCommandLimits.Placed(Preset, Centre, HeadingDeg, LengthM, Side);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            AirportPreset preset = AirportPresets.Find(Preset);
            if (preset == null)
            {
                Reason = Translations.Mark("Unknown airport type.");
                return;
            }

            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (!Editor && budget != null)
            {
                long estimate = AirportEditor.PresetCostCents(entityManager, preset, Centre, HeadingDeg, LengthM, Side, Level);
                if (estimate > 0 && !budget.CanAfford(estimate + (Level ? AirportEditor.UnchargedEarthworksCents(entityManager) : 0)))
                {
                    Reason = Translations.Mark("The city cannot afford it.");
                    return;
                }
            }

            double earthworks = GameSession.TerraformSpent;
            Airport airport = AirportEditor.PlacePreset(entityManager, preset, Centre, HeadingDeg, LengthM, Side, tick, Editor, out string reason, out long cost, Level);
            EarthworksCents = (long)math.round((GameSession.TerraformSpent - earthworks) * 100.0);
            Reason = reason;
            if (airport == null)
            {
                return;
            }

            Placed = airport.Number;
            CostCents = cost;
            if (cost > 0 && budget != null)
            {
                budget.Pay("construction:transport", cost);
                budget.ReportProject(cost, new ProjectSite(preset.Name, Centre.x, Centre.y), ProjectTags.Transport);
            }
        }
    }

    /// <summary>Turns an old airport of the fixed layout into parts where it stands (issue #1415, decision AC14): free and at once; its planes keep their stands.</summary>
    public sealed class ConvertAirportCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;

        public string Reason { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public ConvertAirportCommand(int number) => Number = number;

        public void Apply(EntityManager entityManager, ulong tick) => Reason = AirportEditor.Convert(entityManager, Number);
    }

    /// <summary>Who runs an airport of parts (issue #1415, decision AC4): 0 the city, 1 a concessionaire.</summary>
    public sealed class SetAirportOwnershipCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;
        public readonly int Ownership;

        public string Reason { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public SetAirportOwnershipCommand(int number, AirportOwnership ownership)
        {
            Number = number;
            Ownership = (int)ownership;
        }

        public void Apply(EntityManager entityManager, ulong tick) =>
            Reason = Ownership < 0 || Ownership > (int)AirportOwnership.Concession
                // TRANSLATORS: refusal when a command names an airport owner that does not exist (city, private, concession).
                ? Translations.Mark("Unknown owner.")
                : AirportEditor.SetOwnership(entityManager, Number, (AirportOwnership)Ownership);
    }

    /// <summary>
    /// Adds a part to an airport of parts (issue #1415): its kind and points (a
    /// runway's or taxiway's centre line, an apron's outline, a building's or
    /// stand's middle), its letter, stand kind and bridges, flags, value, count,
    /// heading and footprint as <see cref="AirportPart"/> has them. The
    /// municipality pays its price.
    /// </summary>
    public sealed class AddAirportPartCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly int Number;
        public readonly int Kind;
        public readonly float2[] Points;
        public readonly int Letter;
        public readonly int Stand;
        public readonly int Bridges;
        public readonly int Flags;
        public readonly int Value;
        public readonly int Count;
        public readonly float HeadingDeg;
        public readonly float SizeX, SizeZ, WidthM;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Whether ground too steep for it is levelled first, priced as earthworks (issue #1429).</summary>
        public readonly bool Level;

        /// <summary>The new part's id, 0 when refused.</summary>
        public int Added { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>What levelling the ground took, cents, beside <see cref="CostCents"/>: charged with the other earthworks.</summary>
        public long EarthworksCents { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public AddAirportPartCommand(int number, AirportPart part)
            : this(number, part, GameSession.IsScenarioEditor)
        {
        }

        public AddAirportPartCommand(int number, AirportPart part, bool editor, bool level = false)
        {
            Level = level;
            Number = number;
            Kind = (int)part.Kind;
            Points = new float2[part.Points.Count];
            for (int i = 0; i < Points.Length; i++) Points[i] = new float2(part.Points[i].x, part.Points[i].z);
            Letter = (int)part.Letter;
            Stand = (int)part.Stand;
            Bridges = part.Bridges;
            Flags = part.Flags;
            Value = part.Value;
            Count = part.Count;
            HeadingDeg = part.HeadingDeg;
            SizeX = part.SizeX;
            SizeZ = part.SizeZ;
            WidthM = part.WidthM;
            Editor = editor;
        }

        /// <summary>The part the command carries.</summary>
        public AirportPart Part()
        {
            var p = new AirportPart
            {
                Kind = (AirportPartKind)Kind, Letter = (CodeLetter)System.Math.Max(0, System.Math.Min(5, Letter)), Stand = (StandKind)System.Math.Max(0, System.Math.Min(3, Stand)),
                Bridges = (byte)System.Math.Max(0, System.Math.Min(3, Bridges)), Flags = (byte)Flags, Value = Value, Count = Count,
                HeadingDeg = HeadingDeg, SizeX = SizeX, SizeZ = SizeZ, WidthM = WidthM,
            };
            if (Points != null) foreach (float2 q in Points) p.Points.Add((q.x, q.y));
            return p;
        }

        /// <summary>
        /// Its points and numbers within what a part can have. A point list as
        /// long as a peer likes would keep the airport's checks busy, and a huge
        /// value or count would overflow its price; what its kind can hold is
        /// checked by <see cref="AirportPartLimits"/> (issue #1458).
        /// </summary>
        public string Validate()
        {
            string problem = CommandLimits.First(
                CommandLimits.Range("Kind", Kind, 0, byte.MaxValue),
                CommandLimits.Count("Points", Points, AirCommandLimits.MaxPoints, nullable: false),
                CommandLimits.Range("Letter", Letter, 0, (int)CodeLetter.F),
                CommandLimits.Range("Stand", Stand, 0, byte.MaxValue),
                CommandLimits.Range("Bridges", Bridges, 0, byte.MaxValue),
                CommandLimits.Range("Flags", Flags, 0, byte.MaxValue),
                CommandLimits.Range("Value", Value, -AirCommandLimits.MaxValue, AirCommandLimits.MaxValue),
                CommandLimits.Range("Count", Count, -AirCommandLimits.MaxValue, AirCommandLimits.MaxValue),
                AirCommandLimits.Heading(HeadingDeg),
                AirCommandLimits.Length("SizeX", SizeX),
                AirCommandLimits.Length("SizeZ", SizeZ),
                AirCommandLimits.Length("Width", WidthM));
            if (problem != null) return problem;
            foreach (float2 p in Points)
            {
                problem = AirCommandLimits.At("Points", p);
                if (problem != null) return problem;
            }

            // A seaplane base's and a heliport's parts have commands of their own, with their own checks and what comes with them.
            if (SeaplanePartCatalog.IsWaterPart((AirportPartKind)Kind) || HeliportCatalog.IsHeliKind((AirportPartKind)Kind)) return $"A {(AirportPartKind)Kind} is not built with an airport's parts";
            return AirportPartLimits.Problem(Part());
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!AirportPartKinds.IsKnown(Kind) || Points == null || Points.Length == 0)
            {
                Reason = Translations.Mark("There is no such part.");
                return;
            }

            AirportPart part = Part();
            MunicipalBudget budget = EconomySession.Current?.Budget;
            long price = AirportPartCatalog.PriceCents(part) + (Editor ? 0 : AirportEditor.PartWoodCents(AirportEditor.Book(entityManager).Find(Number), part)); // with the wood it fells (#1823)
            if (!Editor && budget != null && price > 0 && !budget.CanAfford(price))
            {
                Reason = Translations.Mark("The city cannot afford it.");
                return;
            }

            double earthworks = GameSession.TerraformSpent;
            Added = AirportEditor.AddPart(entityManager, Number, part, Editor, out string reason, out long cost, Level,
                Editor || budget == null ? (System.Func<long, bool>)null : cents => budget.CanAfford(cents + AirportEditor.UnchargedEarthworksCents(entityManager)));
            EarthworksCents = (long)math.round((GameSession.TerraformSpent - earthworks) * 100.0);
            Reason = reason;
            CostCents = cost;
            if (Added != 0 && cost > 0 && budget != null) budget.Pay("construction:transport", cost);
        }
    }

    /// <summary>Takes a part away from an airport of parts (issue #1415); never its only runway.</summary>
    public sealed class RemoveAirportPartCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;
        public readonly int PartId;

        public bool Removed { get; private set; }
        public string Reason { get; private set; }

        public string Permission => Permissions.TransportRemove;

        public RemoveAirportPartCommand(int number, int partId)
        {
            Number = number;
            PartId = partId;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Removed = AirportEditor.RemovePart(entityManager, Number, PartId, out string reason);
            Reason = reason;
        }
    }

    /// <summary>
    /// Sets how many of a processor a terminal hall holds (issue #1416, decision
    /// AT1; <see cref="AirportEditor.SetProcessors"/>): check-in desks, bag drops,
    /// security lanes, passport desks, reclaim belts (letter D and up: wide-body
    /// belts) or the shops' m². More are built and paid for; fewer are taken away.
    /// </summary>
    public sealed class SetAirportProcessorsCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;
        public readonly int HallId;
        public readonly int Kind;
        public readonly int Letter;
        public readonly int Count;
        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public bool Done { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public SetAirportProcessorsCommand(int number, int hallId, AirportPartKind kind, CodeLetter letter, int count)
            : this(number, hallId, kind, letter, count, GameSession.IsScenarioEditor)
        {
        }

        public SetAirportProcessorsCommand(int number, int hallId, AirportPartKind kind, CodeLetter letter, int count, bool editor)
        {
            Number = number;
            HallId = hallId;
            Kind = (int)kind;
            Letter = (int)letter;
            Count = count;
            Editor = editor;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            var kind = (AirportPartKind)System.Math.Max(0, System.Math.Min(255, Kind));
            var letter = (CodeLetter)System.Math.Max(0, System.Math.Min(5, Letter));
            MunicipalBudget budget = EconomySession.Current?.Budget;
            Reason = AirportEditor.SetProcessors(entityManager, Number, HallId, kind, letter, Count, Editor, out long cost);
            CostCents = cost;
            Done = Reason == null;
            if (Done && cost > 0 && budget != null) budget.Pay("construction:transport", cost);
        }
    }

    /// <summary>Sets what a runway of an airport of parts is used for (issue #1419): mixed, arrivals or departures.</summary>
    public sealed class SetRunwayUseCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;
        public readonly int PartId;
        public readonly int Use;

        public string Reason { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public SetRunwayUseCommand(int number, int partId, RunwayUse use)
        {
            Number = number;
            PartId = partId;
            Use = (int)use;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Reason = Use < 0 || Use > (int)RunwayUse.Departures
                ? Translations.Mark("There is no such part.")
                : AirportEditor.SetRunwayUse(entityManager, Number, PartId, (RunwayUse)Use);
        }
    }
}
