using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Builds a ready-made seaplane base (issue #1424, <see cref="SeaplanePresets"/>): its
    /// preset, its first waterlane's middle, heading and length, and the side its berths and
    /// buildings stand on (+1 right of the heading, -1 left). The municipality pays the sum of its
    /// parts. Refused, with <see cref="Reason"/>, where the city cannot afford it or the checks
    /// refuse it (the water too shallow, a waterlane over a shipping channel, ...).
    /// </summary>
    public sealed class PlaceSeaplaneBaseCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly string Preset;
        public readonly float2 Centre;
        public readonly float HeadingDeg;
        public readonly float LengthM;
        public readonly int Side;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>The base's number once built, 0 otherwise.</summary>
        public int Placed { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public PlaceSeaplaneBaseCommand(string preset, float2 centre, float headingDeg, float lengthM, int side)
            : this(preset, centre, headingDeg, lengthM, side, GameSession.IsScenarioEditor)
        {
        }

        public PlaceSeaplaneBaseCommand(string preset, float2 centre, float headingDeg, float lengthM, int side, bool editor)
        {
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
            AirportPreset preset = SeaplanePresets.Find(Preset);
            if (preset == null)
            {
                Reason = Translations.Mark("Unknown seaplane base.");
                return;
            }

            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (!Editor && budget != null)
            {
                long estimate = SeaplaneSystem.PresetCostCents(entityManager, preset, Centre, HeadingDeg, LengthM, Side);
                if (estimate > 0 && !budget.CanAfford(estimate))
                {
                    Reason = Translations.Mark("The city cannot afford it.");
                    return;
                }
            }

            SeaplaneBase placed = SeaplaneSystem.PlacePreset(entityManager, preset, Centre, HeadingDeg, LengthM, Side, Editor, out string reason, out long cost);
            Reason = reason;
            if (placed == null) return;
            Placed = placed.Id;
            CostCents = cost;
            if (cost > 0 && budget != null)
            {
                budget.Pay("construction:transport", cost);
                budget.ReportProject(cost, new ProjectSite(preset.Name, Centre.x, Centre.y), ProjectTags.Transport);
            }
        }
    }

    /// <summary>Takes a seaplane base down, by number, with the lines that touch it. Permission: removing transport.</summary>
    public sealed class RemoveSeaplaneBaseCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;

        public bool Removed { get; private set; }

        public string Permission => Permissions.TransportRemove;

        public RemoveSeaplaneBaseCommand(int number)
        {
            Number = number;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            SeaplaneSystem system = SeaplaneSystem.Of(entityManager.World);
            if (system == null) return;
            Removed = system.Book.Remove(Number);
            if (Removed) system.Lines.RemoveBase(Number);
        }
    }

    /// <summary>
    /// Opens a seaplane line (issue #1424, decision AW2) of <see cref="Type"/> (a
    /// <c>seaplane-services</c> type) between two bases. Refused, with <see cref="Reason"/>, when a
    /// base or the type is unknown or not open, the hop is not one a shuttle flies, or the water
    /// at a base does not take the craft (<see cref="SeaplaneReview.Refusal"/>).
    /// </summary>
    public sealed class AddSeaplaneLineCommand : ISimCommand
    {
        public readonly string Type;
        public readonly int FromBase;
        public readonly int ToBase;

        public int Number { get; private set; }
        public string Reason { get; private set; }

        public AddSeaplaneLineCommand(string type, int fromBase, int toBase)
        {
            Type = type;
            FromBase = fromBase;
            ToBase = toBase;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            SeaplaneSystem system = SeaplaneSystem.Of(entityManager.World);
            SeaplaneServiceType type = Type == null ? null : TransportContent.Current.SeaplaneServices.Find(Type);
            if (system == null || type == null)
            {
                Reason = Translations.Mark("There is no such seaplane service.");
                return;
            }

            SeaplaneBase from = system.Book.Find(FromBase), to = system.Book.Find(ToBase);
            if (from == null || to == null)
            {
                Reason = Translations.Mark("There is no seaplane base there.");
                return;
            }

            long today = long.MinValue;
            using (EntityQuery q = entityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>()))
            {
                if (q.TryGetSingleton(out SimClock clock)) today = clock.DayNumber;
            }

            Number = system.Lines.Add(Type, new SeaplaneStop(from), new SeaplaneStop(to), type, SeaplaneSystem.NeedsOf(type), today, SeaplaneSystem.DepthAt, out string reason);
            Reason = reason;
        }
    }

    /// <summary>Closes a seaplane line, by number.</summary>
    public sealed class RemoveSeaplaneLineCommand : ISimCommand
    {
        public readonly int Number;

        public bool Removed { get; private set; }

        public RemoveSeaplaneLineCommand(int number)
        {
            Number = number;
        }

        public void Apply(EntityManager entityManager, ulong tick) => Removed = SeaplaneSystem.Of(entityManager.World)?.Lines.Remove(Number) ?? false;
    }
}
