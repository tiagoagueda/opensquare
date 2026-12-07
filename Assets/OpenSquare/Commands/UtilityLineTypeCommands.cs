using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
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
    /// same voltage, a power line of another voltage (<see cref="LineTypeChanges"/>).
    /// The card sends <see cref="ChangeUtilityLinesCommand"/>, which does the
    /// same for a run or a stretch. The old line is dug up and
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

        /// <summary>What it changed, for its undo (<see cref="NetworkEditUndo"/>).</summary>
        [Net.NotSent] public LineEdit Edit { get; private set; }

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

            string was = entityManager.GetComponentData<UtilityLine>(line).Type.ToString();
            UtilityLineChange.Apply(entityManager, line, to);
            Changed = true;
            UtilityLineChange.Ends(entityManager, line, out float3 a, out float3 b);
            CostCents = PlaceUtilityFacilityCommand.Charge(entityManager, to.Layer, cost, free,
                new ProjectSite(to.EnglishName, (a.x + b.x) * 0.5f, (a.z + b.z) * 0.5f));
            Edit = new LineEdit((a + b) * 0.5f, was, to.Id, CostCents);
        }
    }

    /// <summary>
    /// Changes several drawn lines to another type or voltage at once (issue
    /// #435): a whole run, or the stretch the player dragged along, from a
    /// line's card. Each line is aimed at by its middle (<see cref="Points"/>),
    /// checked as <see cref="ChangeUtilityLineTypeCommand"/> checks one, and
    /// changed in one go (<see cref="UtilityLineChange.ApplyAll"/>), so a run
    /// changing voltage keeps its joints between its own lines. All or
    /// nothing: the first refusal stops the whole change. The city pays the new
    /// type along every line, or the concessionaire does; the state's lines
    /// are the state's to change, as for one line.
    /// </summary>
    public sealed class ChangeUtilityLinesCommand : ISimCommand, IWorldGovernedCommand, IValidatedCommand
    {
        public readonly float3[] Points;
        public readonly string Type;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Done as the state (see <see cref="PlaceUtilityFacilityCommand.AsState"/>).</summary>
        public bool AsState { get; set; }

        /// <summary>Lines changed.</summary>
        public int Changed { get; private set; }

        public long CostCents { get; private set; }
        public string Reason { get; private set; }

        /// <summary>What it changed, line by line, for its undo (<see cref="NetworkEditUndo"/>).</summary>
        [Net.NotSent] public List<LineEdit> Edits { get; private set; } = new List<LineEdit>();

        public ChangeUtilityLinesCommand(float3[] points, string type) : this(points, type, GameSession.IsScenarioEditor)
        {
        }

        public ChangeUtilityLinesCommand(float3[] points, string type, bool editor)
        {
            Points = points ?? System.Array.Empty<float3>();
            Type = type;
            Editor = editor;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Count("Points", Points, NetworkRuns.MaxPieces, nullable: false),
            CommandLimits.Given("Type", Type));

        /// <summary>The lines aimed at, each once, in the order sent.</summary>
        List<Entity> Lines(EntityManager em)
        {
            var lines = new List<Entity>();
            foreach (float3 p in Points ?? System.Array.Empty<float3>())
            {
                Entity line = UtilityEditor.FindLine(em, p, ChangeUtilityLineTypeCommand.Reach);
                if (line != Entity.Null && !lines.Contains(line)) lines.Add(line);
            }

            return lines;
        }

        /// <summary><c>state.grid</c> when done as the state on another level's line, old or new; else the municipality's.</summary>
        public string PermissionIn(EntityManager em)
        {
            UtilityRules rules = UtilityRules.Current;
            LineType to = UtilityCatalog.Line(Type);
            if (Transmission.IsStateWork(rules, AsState, Editor, to)) return Permissions.StateGrid;
            foreach (Entity line in Lines(em))
            {
                LineType from = UtilityCatalog.Line(em.GetComponentData<UtilityLine>(line).Type.ToString());
                if (Transmission.IsStateWork(rules, AsState, Editor, from)) return Permissions.StateGrid;
            }

            return Permissions.UtilitiesBuild;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            LineType to = UtilityCatalog.Line(Type);
            List<Entity> lines = Lines(entityManager);
            if (lines.Count == 0)
            {
                Reason = Translations.Mark("There is no utility line there.");
                return;
            }

            long cost = 0;
            var costs = new List<long>(lines.Count);
            foreach (Entity line in lines)
            {
                if ((Reason = UtilityLineChange.Check(entityManager, line, to, Editor, AsState)) != null)
                {
                    return;
                }

                long one = UtilityLineChange.CostCents(entityManager, line, to);
                costs.Add(one);
                cost += one;
            }

            bool free = Editor || Transmission.IsStateWork(UtilityRules.Current, AsState, Editor, to);
            if ((Reason = PlaceUtilityFacilityCommand.CannotAfford(entityManager, to.Layer, cost, free)) != null)
            {
                return;
            }

            var was = new List<string>(lines.Count);
            var middles = new List<float3>(lines.Count);
            foreach (Entity line in lines)
            {
                was.Add(entityManager.GetComponentData<UtilityLine>(line).Type.ToString());
                middles.Add(UtilityLineChange.Middle(entityManager, line));
            }

            UtilityLineChange.ApplyAll(entityManager, lines, to);
            Changed = lines.Count;
            CostCents = PlaceUtilityFacilityCommand.Charge(entityManager, to.Layer, cost, free, new ProjectSite(to.EnglishName, middles[0].x, middles[0].z));
            Edits = new List<LineEdit>(lines.Count);
            for (int i = 0; i < lines.Count; i++)
            {
                Edits.Add(new LineEdit(middles[i], was[i], to.Id, CostCents > 0 ? costs[i] : 0));
            }
        }
    }
}
