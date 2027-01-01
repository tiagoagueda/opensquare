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
    /// Builds a ready-made heliport or vertiport of parts (issue #1423,
    /// <see cref="HeliportPresets"/>): its preset, its first pad's middle and the heading of its
    /// first approach path. The municipality pays the sum of its parts. Refused, with
    /// <see cref="Reason"/>, where the city cannot afford it or the parts' checks or the ground do not allow it.
    /// </summary>
    public sealed class PlaceHeliportCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly string Preset;
        public readonly float2 At;
        public readonly float HeadingDeg;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>The heliport's number once built, 0 otherwise.</summary>
        public int Placed { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public PlaceHeliportCommand(string preset, float2 at, float headingDeg)
            : this(preset, at, headingDeg, GameSession.IsScenarioEditor)
        {
        }

        public PlaceHeliportCommand(string preset, float2 at, float headingDeg, bool editor)
        {
            Preset = preset;
            At = at;
            HeadingDeg = headingDeg;
            Editor = editor;
        }

        public string Validate() => AirCommandLimits.Placed(Preset, At, HeadingDeg);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            AirportPreset preset = AirportPresets.Find(Preset);
            if (preset == null || preset.Kind != AirportPresetKind.Heliport)
            {
                Reason = Translations.Mark("Unknown airport type.");
                return;
            }

            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (!Editor && budget != null)
            {
                long estimate = HeliportEditor.PresetCostCents(entityManager, preset, At, HeadingDeg);
                if (estimate > 0 && !budget.CanAfford(estimate))
                {
                    Reason = Translations.Mark("The city cannot afford it.");
                    return;
                }
            }

            Heliport heliport = HeliportEditor.PlacePreset(entityManager, preset, At, HeadingDeg, Editor, out string reason, out long cost);
            Reason = reason;
            if (heliport == null) return;
            Placed = heliport.Number;
            CostCents = cost;
            if (cost > 0 && budget != null)
            {
                budget.Pay("construction:transport", cost);
                budget.ReportProject(cost, new ProjectSite(preset.Name, heliport.At.x, heliport.At.z), ProjectTags.Transport);   // its first pad, by which its opening finds it (#1703)
            }
        }
    }

    /// <summary>Takes down the heliport or vertiport whose pad is nearest a point (within <see cref="Radius"/> metres; issue #1423).</summary>
    public sealed class RemoveHeliportCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly float2 Point;
        public readonly float Radius;

        public bool Removed { get; private set; }

        public string Permission => Permissions.TransportRemove;

        public RemoveHeliportCommand(float2 point, float radius = 0f)
        {
            Point = point;
            Radius = radius > 0f ? radius : 30f;
        }

        public string Validate() => CommandLimits.First(AirCommandLimits.At("Point", Point), AirCommandLimits.Length("Radius", Radius));

        public void Apply(EntityManager entityManager, ulong tick) => Removed = HeliportEditor.Remove(entityManager, Point, Radius);
    }
}
