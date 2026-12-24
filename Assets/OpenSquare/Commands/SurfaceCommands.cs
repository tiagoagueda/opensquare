using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads.Paint;
using OpenSquare.Core.Surfaces;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Surfaces;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Lays an area, a strip, a stamp or a plaza where it was drawn (issues #701 and #702;
    /// docs/SURFACES.md). What it lies on is found as it applies (<see cref="SurfaceAnchoring.Laid"/>),
    /// so a strip along a street becomes one item for each block. The municipality pays; in the
    /// scenario editor it is free. Refused, with <see cref="Reason"/>, where the shape does not
    /// work, something stands in a plaza's way or the city cannot afford it.
    /// </summary>
    public sealed class PaintSurfaceCommand : ISimCommand, IGovernedCommand, IPlacedCommand, IIssuedCommand, IValidatedCommand
    {
        public readonly SurfaceKind Kind;

        /// <summary>A key of <see cref="SurfaceMaterials"/>, or of <see cref="SurfaceStamps"/> for a stamp.</summary>
        public readonly string Material;

        /// <summary>The corners, line or place, on the map (x, z).</summary>
        public readonly float2[] Points;

        /// <summary>A strip's width, metres.</summary>
        public readonly float Width;

        /// <summary>A stamp's heading, and the way an area's pattern runs, degrees clockwise from north.</summary>
        public readonly float Yaw;

        /// <summary>A stamp's size against its usual size.</summary>
        public readonly float Scale;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>The word painted, or a road picture's key (#1406); empty for the kinds without one.</summary>
        public readonly string Text = string.Empty;

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>The numbers of the items laid; empty when it was refused.</summary>
        public uint[] Laid { get; private set; } = System.Array.Empty<uint>();
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>The first point of each item laid, for undo.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        /// <summary>A plaza is public works, as a street; paint is dressing, as a tree.</summary>
        public string Permission => PermissionFor(Kind);

        public static string PermissionFor(SurfaceKind kind) => kind == SurfaceKind.Plaza || RoadPaint.Guides(kind) ? Permissions.RoadsBuild : Permissions.PropsPlace;

        public PaintSurfaceCommand(SurfaceKind kind, string material, float2[] points, float width = 0f, float yaw = 0f, float scale = 1f)
            : this(kind, material, points, width, yaw, scale, GameSession.IsScenarioEditor)
        {
        }

        public PaintSurfaceCommand(SurfaceKind kind, string material, float2[] points, float width, float yaw, float scale, bool editor)
        {
            Kind = kind;
            Material = material;
            Points = points;
            Width = width;
            Yaw = yaw;
            Scale = scale;
            Editor = editor;
        }

        /// <summary>With a word or picture (#1406).</summary>
        public PaintSurfaceCommand(SurfaceKind kind, string material, float2[] points, string text, float width, float yaw, float scale)
            : this(kind, material, points, width, yaw, scale)
        {
            Text = text ?? string.Empty;
        }

        public string Validate()
        {
            string problem = CommandLimits.First(
                CommandLimits.Given("Material", Material),
                Text != null && Text.Length > RoadLettering.MaxLength ? "Text is too long" : null,
                CommandLimits.Count("Points", Points, SurfaceRules.MaxPoints, nullable: false),
                CommandLimits.Range("Width", Width, 0f, SurfaceRules.MaxStripWidth),
                CommandLimits.Range("Yaw", Yaw, -3600f, 3600f),
                CommandLimits.Range("Scale", Scale, SurfaceRules.MinScale, SurfaceRules.MaxScale));
            if (problem != null) return problem;
            if (Points.Length == 0) return "Points is empty";
            foreach (float2 p in Points)
            {
                problem = CommandLimits.First(
                    CommandLimits.Range("Point x", p.x, -MapDefinition.MaxSide, MapDefinition.MaxSide),
                    CommandLimits.Range("Point z", p.y, -MapDefinition.MaxSide, MapDefinition.MaxSide));
                if (problem != null) return problem;
            }

            return null;
        }

        public IEnumerable<float2> PlacesIn(EntityManager em) => Points ?? System.Array.Empty<float2>();

        /// <summary>What is drawn, before the layer decides what it lies on.</summary>
        SurfaceItem Drawn() => new SurfaceItem { Kind = Kind, Material = Material, Points = Points, Width = Width, Yaw = Yaw, Scale = Scale, Text = Text ?? string.Empty };

        /// <summary>Why it may not be laid (marked for translation), or null; and its price. The tools ask before the click.</summary>
        public string Refusal(EntityManager em, out long cents)
        {
            SurfaceItem drawn = Drawn();
            cents = 0;
            string reason = SurfaceSiting.Reason(SurfaceRules.Check(drawn));
            if (reason != null) return reason;
            cents = Editor ? 0 : SurfaceRules.CostCents(drawn);
            reason = SurfaceSiting.Refusal(em, drawn);
            if (reason != null) return reason;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            return cents > 0 && budget != null && !budget.CanAfford(cents) ? Translations.Mark("The city cannot afford it.") : null;
        }

        public void Apply(EntityManager em, ulong tick)
        {
            Reason = Refusal(em, out long cents);
            if (Reason != null) return;
            SurfaceLayer layer = SurfaceLayerState.Of(em);
            List<SurfaceItem> items = SurfaceAnchoring.Laid(SurfaceRoads.Frame(em), Drawn());
            if (items != null && RoadPaint.AlongLane(Kind)) items.RemoveAll(i => i.Anchor.Kind != SurfaceAnchorKind.Segment); // over a junction there is no lane
            if (items == null)
            {
                Reason = SurfaceSiting.Reason(SurfaceProblem.TooLarge);
                return;
            }

            if (layer.Count + items.Count > SurfaceRules.MaxItems || layer.IsFull)
            {
                Reason = Translations.Mark("The city has as much painted ground as it can keep. Remove some first.");
                return;
            }

            long now = WaterworksCommandRules.NowMs(em), left = cents;
            var laid = new List<uint>();
            var at = new List<float3>();
            double whole = 0;
            foreach (SurfaceItem item in items) whole += SurfaceRules.SquareMetres(item);
            for (int i = 0; i < items.Count; i++)
            {
                SurfaceItem item = items[i];
                item.BuiltMs = now;

                // Each stretch carries its share of what was paid, the last what is left, so an undo gives back all of it.
                item.CostCents = i == items.Count - 1 || whole <= 0 ? left : math.min(left, (long)(cents * (SurfaceRules.SquareMetres(item) / whole)));
                left -= item.CostCents;
                laid.Add(layer.Add(item));
                at.Add(new float3(item.World[0].x, 0f, item.World[0].y));
            }

            Laid = laid.ToArray();
            UndoPoints = at.ToArray();
            CostCents = cents;
            if (cents <= 0) return;
            GameSession.RoadSpent += cents / 100.0;
            EconomySession.Current?.Budget?.Pay("construction:roads", cents);
        }
    }

    /// <summary>Takes one item off the surface layer, by its number. Nothing is paid back: that is undo's.</summary>
    public sealed class RemoveSurfaceCommand : ISimCommand, IWorldGovernedCommand, IPlacedCommand
    {
        public readonly uint Id;
        public bool Removed { get; private set; }

        public RemoveSurfaceCommand(uint id) => Id = id;

        SurfaceItem Item(EntityManager em) => SurfaceLayerState.Find(em)?.Get(Id);

        public string PermissionIn(EntityManager em) =>
            Item(em) is SurfaceItem item && PaintSurfaceCommand.PermissionFor(item.Kind) == Permissions.RoadsBuild ? Permissions.RoadsDemolish : Permissions.PropsPlace;

        public IEnumerable<float2> PlacesIn(EntityManager em) => Item(em)?.World ?? System.Array.Empty<float2>();

        public void Apply(EntityManager em, ulong tick) => Removed = SurfaceLayerState.Find(em)?.Remove(Id) ?? false;
    }

    /// <summary>Where ground may be painted or a plaza paved, for the command and for the tools before the click.</summary>
    public static class SurfaceSiting
    {
        /// <summary>How far apart a plaza's ground is looked at, metres: at least the first, at most the second.</summary>
        const float FinestStep = 2f, CoarsestStep = 5f;

        /// <summary>What is wrong with a shape, marked for translation; null when nothing is.</summary>
        public static string Reason(SurfaceProblem problem) => problem switch
        {
            SurfaceProblem.None => null,
            SurfaceProblem.TooFewPoints => Translations.Mark("Draw more points."),
            SurfaceProblem.TooManyPoints => Translations.Mark("There are too many points. Draw it in parts."),
            SurfaceProblem.CrossesItself => Translations.Mark("The outline crosses itself."),
            SurfaceProblem.TooSmall => Translations.Mark("It is too small."),
            SurfaceProblem.TooLarge => Translations.Mark("It is too large. Draw it in parts."),
            _ => Translations.Mark("That cannot be laid."),
        };

        /// <summary>Why the ground does not take it, marked for translation; null when it does. Paint only needs dry land on the map; a plaza needs room.</summary>
        public static string Refusal(EntityManager em, SurfaceItem drawn)
        {
            SurfaceFrame frame = SurfaceRoads.Frame(em);
            foreach (float2 p in drawn.Points)
            {
                if (!OnMap(p)) return Translations.Mark("It runs off the map.");
                if (Wet(p) && (drawn.Kind == SurfaceKind.Plaza || frame.RoadAt(p).Kind == SurfaceAnchorKind.Ground)) return Translations.Mark("It cannot lie in the water.");
            }

            if (RoadPaint.Is(drawn.Kind)) return RoadPaintSiting.Refusal(em, frame, drawn); // #1406
            return drawn.Kind == SurfaceKind.Plaza ? PlazaRefusal(em, drawn.Points) : null;
        }

        static bool OnMap(float2 p)
        {
            if (!MapSession.HasMap) return true;
            MapDefinition d = MapSession.Current.Definition;
            return p.x >= d.Min.x && p.y >= d.Min.y && p.x <= d.Max.x && p.y <= d.Max.y;
        }

        static bool Wet(float2 p) => MapSession.HasMap && MapSession.Current.IsWater(p);

        /// <summary>What stands on a plaza's ground: a carriageway or track, a building, a service, another plaza or water. Footpaths may cross it.</summary>
        static string PlazaRefusal(EntityManager em, float2[] corners)
        {
            SurfaceLayer layer = SurfaceLayerState.Find(em);
            float2 lo = corners[0], hi = corners[0];
            foreach (float2 p in corners)
            {
                lo = math.min(lo, p);
                hi = math.max(hi, p);
            }

            if (layer != null)
            {
                var near = new List<SurfaceItem>();
                layer.InRect(new float4(lo.x, lo.y, hi.x, hi.y), near);
                foreach (SurfaceItem other in near)
                {
                    if (other.Kind == SurfaceKind.Plaza && SurfaceGeometry.Overlap(other.World, corners)) return Translations.Mark("There is a plaza in the way.");
                }
            }

            PropObstacles obstacles = PropSiting.Obstacles(em, new float4(lo.x - 12f, lo.y - 12f, hi.x + 12f, hi.y + 12f));
            float step = math.clamp((float)math.sqrt(SurfaceGeometry.Area(corners) / 1500.0), FinestStep, CoarsestStep);
            string Blocked(float2 p)
            {
                PropBlock block = obstacles.Count == 0 ? PropBlock.None : obstacles.Blocking(p.x, p.y, 0f, 0.05f, 0.05f);
                if (block != PropBlock.None && block != PropBlock.Junction) return PropSiting.Reason(block);
                return Wet(p) ? Translations.Mark("It cannot lie in the water.") : null;
            }

            for (int i = 0; i < corners.Length; i++)
            {
                float2 a = corners[i], b = corners[(i + 1) % corners.Length];
                int pieces = math.max(1, (int)math.ceil(math.distance(a, b) / FinestStep));
                for (int k = 0; k < pieces; k++)
                {
                    if (Blocked(a + (b - a) * (k / (float)pieces)) is string edge) return edge;
                }
            }

            for (float x = lo.x + step * 0.5f; x < hi.x; x += step)
            {
                for (float z = lo.y + step * 0.5f; z < hi.y; z += step)
                {
                    var p = new float2(x, z);
                    if (SurfaceGeometry.Contains(corners, p) && Blocked(p) is string inside) return inside;
                }
            }

            return null;
        }
    }

    /// <summary>Undo of painted ground and plazas (<see cref="PaintSurfaceCommand"/>): the items laid then where they still lie, all that was paid given back.</summary>
    sealed class SurfaceUndo : IUndoKind
    {
        public UndoKind Kind => UndoKind.SurfacePaint;

        public UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is PaintSurfaceCommand paint && paint.UndoPoints?.Length > 0 // null in a session's copy that was refused: no constructor ran
                ? new UndoEntry<UndoBuildCommand>(UndoKind.SurfacePaint, 1, now, paint.CostCents,
                    UndoBuildCommand.ForPlaces(UndoKind.SurfacePaint, builtMs, builtTick, paint.UndoPoints))
                : null;

        /// <summary>The items the undo names: for each of its points the newest laid at its millisecond that starts there.</summary>
        static List<SurfaceItem> Find(EntityManager em, UndoBuildCommand undo)
        {
            var found = new List<SurfaceItem>();
            SurfaceLayer layer = SurfaceLayerState.Find(em);
            if (layer == null || undo.Points == null) return found;
            var near = new List<SurfaceItem>();
            foreach (float3 p in undo.Points)
            {
                layer.InRect(new float4(p.x - BuildRecords.Reach, p.z - BuildRecords.Reach, p.x + BuildRecords.Reach, p.z + BuildRecords.Reach), near);
                SurfaceItem newest = null;
                foreach (SurfaceItem item in near)
                {
                    if (!BuildRecords.Undoable(item.BuiltMs, undo.BuiltMs) || !BuildRecords.Near(item.World[0].x, item.World[0].y, p.x, p.z) || found.Contains(item)) continue;
                    if (newest == null || item.Id > newest.Id) newest = item;
                }

                if (newest != null) found.Add(newest);
            }

            return found;
        }

        public IEnumerable<string> PermissionsIn(UndoBuildCommand undo, EntityManager em)
        {
            bool plaza = false, paint = false;
            foreach (SurfaceItem item in Find(em, undo))
            {
                bool works = PaintSurfaceCommand.PermissionFor(item.Kind) == PaintSurfaceCommand.PermissionFor(SurfaceKind.Plaza);
                plaza |= works;
                paint |= !works;
            }

            if (plaza) yield return PaintSurfaceCommand.PermissionFor(SurfaceKind.Plaza);
            if (paint || !plaza) yield return PaintSurfaceCommand.PermissionFor(SurfaceKind.Area);
        }

        public IEnumerable<float2> PlacesIn(UndoBuildCommand undo, EntityManager em) => NetworkUndo.Places(undo);

        public UndoOutcome Apply(UndoBuildCommand undo, EntityManager em)
        {
            int removed = 0;
            long cents = 0;
            foreach (SurfaceItem item in Find(em, undo))
            {
                if (!SurfaceLayerState.Find(em).Remove(item.Id)) continue;
                removed++;
                cents += BuildRecords.Refund(item.CostCents, undo.Editor);
            }

            if (cents > 0)
            {
                GameSession.RoadSpent -= cents / 100.0;
                EconomySession.Current?.Budget?.Receive("refund:roads", cents);
            }

            return new UndoOutcome(removed, cents);
        }
    }
}
