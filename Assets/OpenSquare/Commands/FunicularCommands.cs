using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Builds a funicular between two points (see <see cref="FunicularLines"/>),
    /// through the bends between them in order from <see cref="From"/> (issue
    /// #1144; none: straight): the lower end becomes the bottom station. The
    /// municipality pays for the track, the stations and the two cars.
    /// Refused, with <see cref="Reason"/>, where the city cannot afford it,
    /// a bend is too tight or the ground does not suit the type.
    /// </summary>
    public sealed class PlaceFunicularCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        /// <summary>The most bends a funicular may have.</summary>
        public const int MaxBends = 16;

        public readonly string Type;
        public readonly float3 From;
        public readonly float3 To;

        /// <summary>Points the track bends round, in order from <see cref="From"/>; empty for a straight line.</summary>
        public readonly float3[] Bends;

        [Net.RulesOnly] public readonly bool Editor;

        public Entity Placed { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public PlaceFunicularCommand(string type, float3 from, float3 to)
            : this(type, from, to, GameSession.IsScenarioEditor)
        {
        }

        public PlaceFunicularCommand(string type, float3 from, float3 to, bool editor)
            : this(type, from, to, null, editor)
        {
        }

        public PlaceFunicularCommand(string type, float3 from, float3 to, IEnumerable<float3> bends)
            : this(type, from, to, bends, GameSession.IsScenarioEditor)
        {
        }

        public PlaceFunicularCommand(string type, float3 from, float3 to, IEnumerable<float3> bends, bool editor)
        {
            Type = type;
            From = from;
            To = to;
            Bends = bends == null ? new float3[0] : new List<float3>(bends).ToArray();
            Editor = editor;
        }

        public string Validate() => CommandLimits.Count("Bends", Bends, MaxBends);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            FunicularType type = Funiculars.Type(Type);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (type != null && !Editor && budget != null)
            {
                long estimate = FunicularLines.CostCents(entityManager, type, From, To, Bends);
                if (estimate > 0 && !budget.CanAfford(estimate))
                {
                    Reason = Translations.Mark("The city cannot afford it.");
                    return;
                }
            }

            Placed = FunicularLines.Place(entityManager, type, From, To, Bends, tick, Editor, out string reason, out long cost);
            Reason = reason;
            if (Placed != Entity.Null && cost > 0)
            {
                CostCents = cost;
                if (budget != null)
                {
                    budget.Pay("construction:transport", cost);
                    budget.ReportProject(cost, new ProjectSite(type.Name, (From.x + To.x) * 0.5f, (From.z + To.z) * 0.5f), ProjectTags.Transport, ProjectTags.Transit);
                }
            }

            // A funicular is a transit line too, for promises (issue #316).
            if (Placed != Entity.Null && !Editor)
            {
                PoliticsSession.Current?.ReportBuilt(PromiseTags.Transit);
            }
        }
    }

    /// <summary>Sets a funicular's colour in the lines panel (0xRRGGBB; 0 for its number's), by number (#828). Permission <c>transport.lines</c>.</summary>
    public sealed class SetFunicularColourCommand : ISimCommand, IValidatedCommand
    {
        public readonly int Number;
        public readonly int Colour;

        public bool Done { get; private set; }

        public SetFunicularColourCommand(int number, int colour)
        {
            Number = number;
            Colour = colour;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Number", Number, 1, int.MaxValue),
            CommandLimits.Range("Colour", Colour, 0, 0xFFFFFF));

        public void Apply(EntityManager entityManager, ulong tick) => Done = FunicularLines.SetColour(entityManager, Number, Colour);
    }

    /// <summary>Takes up the funicular whose track passes near a point. Addressed by position so replays do not depend on entity ids.</summary>
    public sealed class RemoveFunicularCommand : ISimCommand, IGovernedCommand
    {
        public readonly float3 Point;
        public readonly float Radius;

        /// <summary>Type id of what was removed, or null.</summary>
        public string Removed { get; private set; }

        public string Permission => Permissions.TransportRemove;

        public RemoveFunicularCommand(float3 point, float radius = 10f)
        {
            Point = point;
            Radius = radius;
        }

        public void Apply(EntityManager entityManager, ulong tick) => Removed = FunicularLines.Remove(entityManager, Point, Radius);
    }
}
