using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Places a station part (#1390, plan P4): stairs, a lift, a footbridge, a hall, a canopy, gates, screen doors and the
    /// rest of <see cref="StationPartChecks.Placeable"/>. Laid out and judged by <see cref="StationPartPlacer.Plan"/> (the
    /// parts mode's preview gives the same answer), priced with <see cref="StationPricing.PartCents"/> and paid from the
    /// city's budget (the scenario editor builds for nothing); one undo each (<see cref="UndoKind.StationPart"/>). Refused,
    /// with <see cref="Reason"/>, when a check refuses or the city cannot afford it.
    /// </summary>
    public sealed class PlacePartCommand : ISimCommand, IValidatedCommand, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): whether they need the state's permit to fell a wood (#1823).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly StationPartKind Kind;
        public readonly float3 Point;
        public readonly float Yaw;
        /// <summary>Metres along the platform's segment; NaN: from <see cref="Point"/>.</summary>
        public readonly float Along;
        /// <summary>A stretch's or hall's length, a hall's width, m; 0: the defaults.</summary>
        public readonly float Length;
        public readonly float Width;
        /// <summary>From the platform edge, m; NaN: the kind's default (against the back; a canopy's columns 1 m in from it).</summary>
        public readonly float FromEdge;
        /// <summary>Where the platforms and parts it links stand.</summary>
        public readonly float3[] Links;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Set by an undo that puts back what a bulldoze took: built for nothing. Never sent.</summary>
        [Net.NotSent] public bool Free { get; set; }

        public Entity Placed { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>Where the part stands, for its undo.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public PlacePartCommand(in PartRequest request)
            : this(request.Kind, request.Point, request.Yaw, request.Along, request.Length, request.Width, request.FromEdge, request.Links, GameSession.IsScenarioEditor)
        {
        }

        public PlacePartCommand(StationPartKind kind, float3 point, float yaw, float along, float length, float width, float fromEdge, IEnumerable<float3> links, bool editor)
        {
            Kind = kind;
            Point = point;
            Yaw = yaw;
            Along = along;
            Length = length;
            Width = width;
            FromEdge = fromEdge;
            Links = links == null ? System.Array.Empty<float3>() : new List<float3>(links).ToArray();
            Editor = editor;
        }

        public PartRequest Request => new PartRequest
        {
            Kind = Kind,
            Point = Point,
            Yaw = Yaw,
            Along = Along,
            Length = Length,
            Width = Width,
            FromEdge = FromEdge,
            Links = Links ?? System.Array.Empty<float3>(),
        };

        static bool IsPlace(float3 p) => math.all(math.isfinite(p)) && math.all(math.abs(p) < 1e7f);

        static string NaNOrRange(string what, float v, float min, float max) => float.IsNaN(v) ? null : CommandLimits.Range(what, v, min, max);

        public string Validate()
        {
            if (!StationPartChecks.IsPlaceable(Kind)) return $"station part {(int)Kind} cannot be placed";
            if (!IsPlace(Point)) return "part point is not a place";
            if (Links != null && Links.Length > 16) return "a part links at most 16 things";
            if (Links != null)
            {
                foreach (float3 l in Links)
                {
                    if (!IsPlace(l)) return "link point is not a place";
                }
            }

            return CommandLimits.Range("part yaw", Yaw, -10f, 10f) ??
                NaNOrRange("part position along", Along, 0f, 100000f) ??
                CommandLimits.Range("part length", Length, 0f, 2000f) ??
                CommandLimits.Range("part width", Width, 0f, 200f) ??
                NaNOrRange("part distance from the edge", FromEdge, -1f, 100f);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            StationPartPlan plan = StationPartPlacer.Plan(entityManager, Request);
            if (!plan.Allowed)
            {
                Reason = plan.Reason;
                return;
            }

            long cost = Editor || Free ? 0 : plan.Cents;
            bool free = Editor || Free;
            Core.Forestry.ForestStands.Felling wood = Simulation.Zoning.WoodlandWorks.OfParts(new[] { plan.Part }); // #1823
            long bill = free ? 0 : cost + Simulation.Zoning.WoodlandWorks.FeeCents(wood);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (bill > 0 && budget != null && !budget.CanAfford(bill))
            {
                Reason = Translations.Mark("The city cannot afford it.");
                return;
            }

            if (!free && (Reason = FellingPermit.Refuse(Issuer, wood)) != null) return;

            Placed = StationPartPlacer.Place(entityManager, plan, cost);
            Simulation.Zoning.WoodlandWorks.FellForCity(wood, free);
            CostCents = cost;
            if (cost > 0 && budget != null)
            {
                budget.Pay("construction:transport", cost);
                budget.ReportProject(cost, new ProjectSite(StationPartKinds.Key(Kind), Point.x, Point.z), ProjectTags.Transport, ProjectTags.Transit);
            }

            NetworkBuilt.Stamp(entityManager, Placed, CostCents); // its build day and price, for undo (#902)
            UndoPoints = new[] { entityManager.GetComponentData<StationPart>(Placed).Position };
        }
    }

    /// <summary>
    /// Removes the station part nearest <see cref="Point"/> within <see cref="Radius"/> metres (#1390), with every link to
    /// it. Refused for a box (it goes with its platform) and for the last way to the street from a raised or sunk
    /// platform (B11, <see cref="StationPartPlacer.RemovalRefusal"/>).
    /// </summary>
    public sealed class RemovePartCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly float Radius;

        public bool Removed { get; private set; }
        public string Reason { get; private set; }

        public RemovePartCommand(float3 point, float radius = StationPartPlacer.PartReach)
        {
            Point = point;
            Radius = radius;
        }

        public string Validate() =>
            CommandLimits.Range("radius", Radius, 0f, 100f) ??
            (math.all(math.isfinite(Point)) && math.all(math.abs(Point) < 1e7f) ? null : "point is not a place");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity part = StationPartPlacer.PartAt(entityManager, Point, Radius);
            if (part == Entity.Null)
            {
                Reason = NoPartThere;
                return;
            }

            Reason = StationPartPlacer.RemovalRefusal(entityManager, part);
            if (Reason != null) return;
            StationEditor.RemovePart(entityManager, part);
            StationPartPlacer.Touch();
            Removed = true;
        }

        public static readonly string NoPartThere = Translations.Mark("There is no station part there.");
    }

    /// <summary>Undo of a placed part (<see cref="PlacePartCommand"/>): the part built then where it stood, unless it is the last way out now (B11).</summary>
    sealed class StationPartUndo : IUndoKind
    {
        public UndoKind Kind => UndoKind.StationPart;

        public UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is PlacePartCommand place && place.Placed != Entity.Null && place.UndoPoints.Length == 1
                ? new UndoEntry<UndoBuildCommand>(UndoKind.StationPart, 1, now, place.CostCents,
                    UndoBuildCommand.ForPlaces(UndoKind.StationPart, builtMs, builtTick, place.UndoPoints))
                : null;

        static Entity Find(EntityManager em, UndoBuildCommand undo, out NetworkBuilt built)
        {
            built = NetworkBuilt.Unknown;
            if (undo.Points == null || undo.Points.Length != 1) return Entity.Null;
            float3 p = undo.Points[0];
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>());
            using Unity.Collections.NativeArray<Entity> parts = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in parts)
            {
                float3 at = em.GetComponentData<StationPart>(e).Position;
                if (NetworkUndo.BuiltThen(em, e, undo, out NetworkBuilt b) && BuildRecords.Near(at.x, at.z, p.x, p.z))
                {
                    built = b;
                    return e;
                }
            }

            return Entity.Null;
        }

        public IEnumerable<string> PermissionsIn(UndoBuildCommand undo, EntityManager em)
        {
            yield return Permissions.TransportRemove;
        }

        public IEnumerable<float2> PlacesIn(UndoBuildCommand undo, EntityManager em) => NetworkUndo.Places(undo);

        public UndoOutcome Apply(UndoBuildCommand undo, EntityManager em)
        {
            Entity part = Find(em, undo, out NetworkBuilt built);
            if (part == Entity.Null) return default;
            string refusal = StationPartPlacer.RemovalRefusal(em, part);
            if (refusal != null) return UndoOutcome.Refused(refusal);
            StationEditor.RemovePart(em, part);
            StationPartPlacer.Touch();
            return new UndoOutcome(1, NetworkUndo.Refund(built, undo.Editor, "refund:transport", ProjectTags.Transport, ProjectTags.Transit));
        }
    }
}
