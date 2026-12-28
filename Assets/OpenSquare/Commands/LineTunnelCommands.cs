using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>What the commands on the tunnels of funiculars, monorails and canals share (#1763).</summary>
    public static class LineTunnelRules
    {
        /// <summary>How far from a tunnel's line a command's point may be on the map, metres.</summary>
        public const float Radius = 15f;

        /// <summary>The line tunnel at a point, or null with why not (English, for the UI to translate).</summary>
        public static LineTunnels.Tunnel Find(EntityManager em, float3 point, out string refusal)
        {
            LineTunnels.Tunnel tunnel = LineTunnels.Find(em, point, Radius);
            // TRANSLATORS: Why a tunnel of a funicular, a monorail or a canal cannot be changed: there is none at that place
            refusal = tunnel == null ? Translations.Mark("There is no tunnel of a funicular, monorail or canal there.") : null;
            return tunnel;
        }

        /// <summary>Whose job a tunnel's works are: a canal's as the canal's own, the others' as public transport's.</summary>
        internal static string Permission(EntityManager em, float3 point) =>
            LineTunnels.Find(em, point, Radius)?.Use == TunnelUse.Canal ? Permissions.UtilitiesBuild : Permissions.TransportFacilities;

        internal static bool CanPay(long cents) => cents <= 0 || EconomySession.Current?.Budget is not MunicipalBudget budget || budget.CanAfford(cents);

        internal static void Pay(LineTunnels.Tunnel tunnel, long cents)
        {
            if (cents > 0) EconomySession.Current?.Budget?.Pay(tunnel.Use == TunnelUse.Canal ? "construction:utilities" : "construction:transport", cents);
        }
    }

    /// <summary>
    /// Builds another entrance at one end of a tunnel of a funicular, a monorail or a canal (#1763): the end nearer
    /// <see cref="Point"/> of the tunnel nearest it. The city pays, with taking the old one down; it is works of days beside
    /// the line, which runs on. Permission <c>transport.facilities</c>, for a canal <c>utilities.build</c>.
    /// </summary>
    public sealed class SetLineTunnelEntranceCommand : ISimCommand, IWorldGovernedCommand, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly TunnelPortalKind Kind;
        [Net.RulesOnly] public readonly bool Editor;

        public bool Applied { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>The days of works it started; 0 where it was done at once.</summary>
        public int Days { get; private set; }

        /// <summary>Why it did nothing, in English for the UI to translate; null when applied.</summary>
        public string Refusal { get; private set; }

        public SetLineTunnelEntranceCommand(float3 point, TunnelPortalKind kind)
        {
            Point = point;
            Kind = kind;
            Editor = GameSession.IsScenarioEditor;
        }

        public string Validate() => System.Enum.IsDefined(typeof(TunnelPortalKind), Kind) && Kind != TunnelPortalKind.Auto ? null : "Kind";

        public string PermissionIn(EntityManager em) => LineTunnelRules.Permission(em, Point);

        /// <summary>Which end of a tunnel is the nearer one to a point that has an entrance.</summary>
        public static bool AtEnd(LineTunnels.Tunnel tunnel, float3 point)
        {
            if (tunnel.PortalA == TunnelPortalKind.Auto || tunnel.PortalB == TunnelPortalKind.Auto) return tunnel.PortalA == TunnelPortalKind.Auto;
            return math.distancesq(point.xz, tunnel.B.xz) < math.distancesq(point.xz, tunnel.A.xz);
        }

        /// <summary>What the command would answer, changing nothing: why it cannot be (English, for the UI to translate), or null with its price and days.</summary>
        public static string Check(EntityManager em, LineTunnels.Tunnel tunnel, bool atEnd, TunnelPortalKind kind, bool editor, out long cents, out int days)
        {
            string refusal = LineTunnels.PriceEntrance(em, tunnel, atEnd, kind, out cents, out days);
            if (editor) (cents, days) = (0, 0);
            return refusal;
        }

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            LineTunnels.Tunnel tunnel = LineTunnelRules.Find(em, Point, out string refusal);
            Refusal = refusal;
            if (tunnel == null) return;
            bool atEnd = AtEnd(tunnel, Point);
            Refusal = Check(em, tunnel, atEnd, Kind, Editor, out long cents, out int days);
            if (Refusal == null && !LineTunnelRules.CanPay(cents)) Refusal = Translations.Mark("The city cannot pay for that.");
            if (Refusal != null) return;
            LineTunnels.ChangeEntrance(em, tunnel, atEnd, Kind, days, Editor ? TerraformContext.ScenarioEditor : TerraformContext.Game);
            LineTunnelRules.Pay(tunnel, cents);
            CostCents = cents;
            Days = days;
            Applied = true;
        }
    }

    /// <summary>
    /// Changes how a funicular, a monorail or a canal comes to the end nearer <see cref="Point"/> of its tunnel nearest it (#1763), as
    /// <see cref="SetTunnelMouthCommand"/> does for a road: down a cutting, straight into the hillside, or as the game picks for the ground.
    /// The city pays now, and gets it back if it cannot be made when the works end. Permission <c>transport.facilities</c>, for a canal <c>utilities.build</c>.
    /// </summary>
    public sealed class SetLineTunnelMouthCommand : ISimCommand, IWorldGovernedCommand, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly MouthApproach Approach;
        [Net.RulesOnly] public readonly bool Editor;

        public bool Applied { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>The days of works it started; 0 where it was done at once.</summary>
        public int Days { get; private set; }

        /// <summary>Why it did nothing, in English for the UI to translate; null when applied.</summary>
        public string Refusal { get; private set; }

        public SetLineTunnelMouthCommand(float3 point, MouthApproach approach)
        {
            Point = point;
            Approach = approach;
            Editor = GameSession.IsScenarioEditor;
        }

        public string Validate() => Approach <= MouthApproach.Straight ? null : "Approach";

        public string PermissionIn(EntityManager em) => LineTunnelRules.Permission(em, Point);

        /// <summary>What it would do, with its price and days: none in the scenario editor. Changes nothing.</summary>
        public static LineMouthChange Check(EntityManager em, LineTunnels.Tunnel tunnel, bool atEnd, MouthApproach approach, bool editor)
        {
            LineMouthChange change = LineTunnels.PlanMouth(em, tunnel, atEnd, approach);
            if (editor) (change.Cents, change.Days) = (0, 0);
            return change;
        }

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            LineTunnels.Tunnel tunnel = LineTunnelRules.Find(em, Point, out string refusal);
            Refusal = refusal;
            if (tunnel == null) return;
            LineMouthChange change = Check(em, tunnel, SetLineTunnelEntranceCommand.AtEnd(tunnel, Point), Approach, Editor);
            Refusal = change.Problem;
            if (Refusal == null && !LineTunnelRules.CanPay(change.Cents)) Refusal = Translations.Mark("The city cannot pay for that.");
            if (Refusal != null) return;
            LineTunnelRules.Pay(tunnel, change.Cents);
            LineTunnels.ChangeApproach(em, tunnel, change, change.Days, change.Cents, Editor ? TerraformContext.ScenarioEditor : TerraformContext.Game);
            CostCents = change.Cents;
            Days = change.Days;
            Applied = true;
        }
    }

    /// <summary>
    /// Lays a utility line through the standing tunnel of a funicular or a monorail nearest a point, or takes it out
    /// (#1763), by the rules of <see cref="SetTunnelLineCommand"/>: room, safety, price, works that close the line or, with
    /// twin bores or a service bore, do so at night only or not at all; a cable of the national grid is the state's to lay
    /// when <see cref="AsState"/>. A canal's tunnel carries none. Permission <c>transport.facilities</c>, or <c>state.grid</c>.
    /// </summary>
    public sealed class SetLineTunnelLineCommand : ISimCommand, IWorldGovernedCommand, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly BoreLine Line;
        public readonly bool On;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Asked of the state (see <see cref="PlaceUtilityFacilityCommand.AsState"/>).</summary>
        public bool AsState { get; set; }

        public bool Applied { get; private set; }
        public long CostCents { get; private set; }
        public int Days { get; private set; }
        public BoreLineWorks Works { get; private set; }

        /// <summary>Why it did nothing, in English for the UI to translate; null when applied.</summary>
        public string Refusal { get; private set; }

        public SetLineTunnelLineCommand(float3 point, BoreLine line, bool on)
        {
            Point = point;
            Line = line;
            On = on;
            Editor = GameSession.IsScenarioEditor;
        }

        public string Validate() => CommandLimits.Range("Line", (long)Line, 0, BoreLines.All.Length - 1);

        public string PermissionIn(EntityManager em) =>
            Transmission.IsStateWork(UtilityRules.Current, AsState, Editor, LineTunnels.TypeOf(Line)) ? Permissions.StateGrid : LineTunnelRules.Permission(em, Point);

        /// <summary>What the command would answer, changing nothing: why it cannot be (English, for the UI to translate), or null with its price, days and how the works go.</summary>
        public static string Check(EntityManager em, LineTunnels.Tunnel tunnel, BoreLine line, bool on, bool editor, bool asState, out long cents, out int days, out BoreLineWorks works)
        {
            (cents, days, works) = (0, 0, BoreLineWorks.Closed);
            LineType type = System.Enum.IsDefined(typeof(BoreLine), line) ? LineTunnels.TypeOf(line) : null;
            // Another level's line is not the municipality's to take out either.
            if ((on || (type != null && Transmission.StateOwns(UtilityRules.Current, type))) && LineTunnels.LineRefusal(em, line, editor, asState, laying: on) is string notOurs) return notOurs;
            string refusal = LineTunnels.PriceLine(em, tunnel, line, on, out cents, out days, out works);
            if (editor || Transmission.IsStateWork(UtilityRules.Current, asState, editor, type)) cents = 0;
            if (editor) days = 0;
            return refusal;
        }

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            LineTunnels.Tunnel tunnel = LineTunnelRules.Find(em, Point, out string refusal);
            Refusal = refusal;
            if (tunnel == null) return;
            Refusal = Check(em, tunnel, Line, On, Editor, AsState, out long cents, out int days, out BoreLineWorks works);
            if (Refusal == null && !LineTunnelRules.CanPay(cents)) Refusal = Translations.Mark("The city cannot pay for that.");
            if (Refusal != null) return;
            LineTunnels.SetLine(em, tunnel, Line, On, days, works, Editor ? TerraformContext.ScenarioEditor : TerraformContext.Game);
            LineTunnelRules.Pay(tunnel, cents);
            CostCents = cents;
            Days = days;
            Works = works;
            Applied = true;
        }
    }
}
