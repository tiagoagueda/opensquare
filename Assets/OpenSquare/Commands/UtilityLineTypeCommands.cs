using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Changes the drawn pipe, cable or wire nearest a point to another type
    /// where it lies (issue #435): a bigger water main, another cable of the
    /// same voltage (<see cref="LineTypeChanges"/>). The old line is dug up and
    /// the new one laid: the city pays the new type along the whole line
    /// (<see cref="UtilityLineChange.CostCents"/>), or the concessionaire
    /// running the layer does. A line of another level's network
    /// (<see cref="Transmission.StateOwns(UtilityRules, LineType)"/>) is the
    /// state's to change: with <see cref="AsState"/> and <c>state.grid</c>,
    /// at no cost to the city. Addressed by position so replays do not depend
    /// on entity ids.
    /// </summary>
    public sealed class ChangeUtilityLineTypeCommand : ISimCommand, IWorldGovernedCommand
    {
        /// <summary>How far from the point the line may pass, metres: the card aims at its middle.</summary>
        public const float Reach = 1f;

        public readonly float3 Point;
        public readonly string Type;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Done as the state (see <see cref="PlaceUtilityFacilityCommand.AsState"/>).</summary>
        public bool AsState { get; set; }

        public bool Changed { get; private set; }
        public long CostCents { get; private set; }
        public string Reason { get; private set; }

        public ChangeUtilityLineTypeCommand(float3 point, string type) : this(point, type, GameSession.IsScenarioEditor)
        {
        }

        public ChangeUtilityLineTypeCommand(float3 point, string type, bool editor)
        {
            Point = point;
            Type = type;
            Editor = editor;
        }

        /// <summary><c>state.grid</c> when done as the state on another level's line, old or new; else the municipality's.</summary>
        public string PermissionIn(EntityManager em)
        {
            UtilityRules rules = UtilityRules.Current;
            Entity line = UtilityEditor.FindLine(em, Point, Reach);
            LineType from = line != Entity.Null ? UtilityCatalog.Line(em.GetComponentData<UtilityLine>(line).Type.ToString()) : null;
            return Transmission.IsStateWork(rules, AsState, Editor, UtilityCatalog.Line(Type)) || Transmission.IsStateWork(rules, AsState, Editor, from)
                ? Permissions.StateGrid
                : Permissions.UtilitiesBuild;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            LineType to = UtilityCatalog.Line(Type);
            Entity line = UtilityEditor.FindLine(entityManager, Point, Reach);
            if ((Reason = UtilityLineChange.Check(entityManager, line, to, Editor, AsState)) != null)
            {
                return;
            }

            bool free = Editor || Transmission.IsStateWork(UtilityRules.Current, AsState, Editor, to);
            long cost = UtilityLineChange.CostCents(entityManager, line, to);
            if ((Reason = PlaceUtilityFacilityCommand.CannotAfford(entityManager, to.Layer, cost, free)) != null)
            {
                return;
            }

            UtilityLineChange.Apply(entityManager, line, to);
            Changed = true;
            UtilityLineChange.Ends(entityManager, line, out float3 a, out float3 b);
            CostCents = PlaceUtilityFacilityCommand.Charge(entityManager, to.Layer, cost, free,
                new ProjectSite(to.EnglishName, (a.x + b.x) * 0.5f, (a.z + b.z) * 0.5f));
        }
    }
}
