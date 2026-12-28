using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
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

        /// <summary>It goes into the ground where it is deep enough (#1679): metres of the rails below the ground at each station.</summary>
        public readonly bool Tunnel;
        public readonly float FromDepth, ToDepth;

        /// <summary>Metres below the ground at each of <see cref="Bends"/>, where the grade then changes; NaN keeps the grade. Empty for one even grade.</summary>
        [Net.AllowNonFinite] public readonly float[] BendDepths;

        /// <summary>What was picked for its tunnels (#1763): the first entrance is the one nearer <see cref="From"/>.</summary>
        public readonly LineTunnelWish Tunnels;

        /// <summary>The design and piers of the bridges it needs (#1765); <see cref="Core.Roads.Bridges.BridgeStyle.Auto"/> for the game's own pick.</summary>
        public readonly Core.Roads.Bridges.BridgeStyle BridgeStyle;
        public readonly Core.Roads.Bridges.BridgeForm BridgeForm;
        public readonly Core.Roads.Bridges.BridgePierForm BridgePiers;

        Core.Roads.Bridges.BridgeAsk Bridges => new Core.Roads.Bridges.BridgeAsk(BridgeStyle, BridgeForm, BridgePiers);

        public FunicularDig Dig => new FunicularDig { Tunnel = Tunnel, BottomDepth = FromDepth, TopDepth = ToDepth, BendDepths = BendDepths, Bridges = Bridges };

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
            : this(type, from, to, bends, default(FunicularDig), editor)
        {
        }

        /// <summary>A line that may go into the ground (#1679); <paramref name="dig"/>'s bottom is <paramref name="from"/>, its top <paramref name="to"/>.</summary>
        public PlaceFunicularCommand(string type, float3 from, float3 to, IEnumerable<float3> bends, FunicularDig dig, bool editor, LineTunnelWish tunnels = default)
        {
            Tunnels = tunnels;
            Tunnel = dig.Tunnel;
            FromDepth = dig.BottomDepth;
            ToDepth = dig.TopDepth;
            BendDepths = dig.BendDepths ?? new float[0];
            BridgeStyle = dig.Bridges.Style;
            BridgeForm = dig.Bridges.Form;
            BridgePiers = dig.Bridges.Pier;
            Type = type;
            From = from;
            To = to;
            Bends = bends == null ? new float3[0] : new List<float3>(bends).ToArray();
            Editor = editor;
        }

        public string Validate()
        {
            string wrong = CommandLimits.First(
                CommandLimits.Count("Bends", Bends, MaxBends),
                CommandLimits.Count("BendDepths", BendDepths, MaxBends),
                CommandLimits.Range("FromDepth", FromDepth, 0f, FunicularTunnels.DeepestStation),
                CommandLimits.Range("ToDepth", ToDepth, 0f, FunicularTunnels.DeepestStation));
            for (int i = 0; wrong == null && BendDepths != null && i < BendDepths.Length; i++)
            {
                if (!float.IsNaN(BendDepths[i])) wrong = CommandLimits.Range("BendDepths", BendDepths[i], -100f, 2_000f);
            }

            return wrong ?? Bridges.Wrong() ?? (Tunnels.Known ? null : "Tunnels");
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            FunicularType type = Funiculars.Type(Type);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (type != null && !Editor && budget != null)
            {
                long estimate = FunicularLines.CostCents(entityManager, type, From, To, Bends, Dig, Tunnels, inGame: true);
                if (estimate > 0 && !budget.CanAfford(estimate))
                {
                    Reason = Translations.Mark("The city cannot afford it.");
                    return;
                }
            }

            Placed = FunicularLines.Place(entityManager, type, From, To, Bends, Dig, Tunnels, tick, Editor, out string reason, out long cost);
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
