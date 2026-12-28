using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Lays a utility line through the standing tunnel nearest a point, from end to end, or takes it out (#1745): a water
    /// main, a cable of some voltage, gas, heating, fibre. The tunnel must have room for it and the line may have to lie
    /// apart from the traffic (<see cref="BoreLines"/>). Its owner pays, more than when the line is built with the
    /// tunnel. It is works of days by the tunnel's length: the tunnel is closed for them, half at a time where it can
    /// be, as for its sidewalks, but for a line in its service bore or gallery, whose works close nothing
    /// (<see cref="BoreLines.Works"/>). A line being laid carries nothing until they end, and one taken out stops
    /// carrying at once (<see cref="TunnelOperationsSystem.SetLine"/>). A line of a layer the ruleset gives the state (a cable of
    /// the national grid) is the state's work when <see cref="AsState"/>, with <c>state.grid</c>, at no cost to the city,
    /// as under a road (<see cref="LayRoadUtilityCommand"/>), but not in a company's tunnel, where only the company orders
    /// works (<see cref="TunnelOwner"/>), a direct-current link of its own among them.
    /// </summary>
    public sealed class SetTunnelLineCommand : ISimCommand, IWorldGovernedCommand, IValidatedCommand, IOwnedCommand, IIssuedCommand
    {
        public readonly float3 Point;
        public readonly BoreLine Line;
        public readonly bool On;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Asked of the state (see <see cref="PlaceUtilityFacilityCommand.AsState"/>).</summary>
        public bool AsState { get; set; }

        public bool Applied { get; private set; }

        /// <summary>What its owner paid, in cents.</summary>
        public long CostCents { get; private set; }

        /// <summary>The days of works it started; 0 where it was done at once.</summary>
        public int Days { get; private set; }

        /// <summary>How those works go: they close the tunnel, or are apart from its traffic in the service bore.</summary>
        public BoreLineWorks Works { get; private set; }

        /// <summary>Why the command did nothing, in English for the UI to translate; null when applied.</summary>
        public string Refusal { get; private set; }

        /// <summary>Who ordered it: only its company's team does in a company's tunnel (<see cref="TunnelOwner"/>).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public SetTunnelLineCommand(float3 point, BoreLine line, bool on)
        {
            Point = point;
            Line = line;
            On = on;
            Editor = GameSession.IsScenarioEditor;
        }

        /// <summary>A line this game knows, checked again for a peer's copy (issue #500).</summary>
        public string Validate() => CommandLimits.Range("Line", (long)Line, 0, BoreLines.All.Length - 1);

        /// <summary>The pipe or cable a line is in the utility catalogue, or null.</summary>
        static LineType TypeOf(BoreLine line)
        {
            (UtilityKind kind, ushort rating) = BoreLines.Module(line);
            return UtilityCatalog.ForModule(kind, rating);
        }

        public IReadOnlyList<string> OwnersIn(EntityManager em) => TunnelOwner.OwnersAt(em, Point);

        /// <summary>The company's own in its tunnel; <c>state.grid</c> for the state's line asked of the state; else the permission of the road or railway in the tunnel.</summary>
        public string PermissionIn(EntityManager em)
        {
            string needed = TunnelOwner.PermissionAt(em, Point, Permissions.RoadsBuild);
            return needed != Permissions.CompanyTunnels && Transmission.IsStateWork(UtilityRules.Current, AsState, Editor, TypeOf(Line)) ? Permissions.StateGrid : needed;
        }

        /// <summary>
        /// What the command would answer for a tunnel, changing nothing: why it cannot be, in English for the UI to
        /// translate, or null with what the tunnel's owner pays (nothing in the scenario editor, or for the state's
        /// own work), the days of works (none in the scenario editor) and how they go: whether they close the tunnel.
        /// The card and the console ask it, so they show what the command will do.
        /// </summary>
        public static string Check(EntityManager em, TunnelOperationsSystem.Tunnel tunnel, BoreLine line, bool on, bool editor, bool asState, out long cents, out int days, out BoreLineWorks works)
        {
            cents = 0;
            days = 0;
            works = BoreLineWorks.Closed;
            // TRANSLATORS: Why a utility line cannot be laid through a tunnel: the game's data has no pipe or cable of that kind. On the tunnel's card and in the console
            if (!System.Enum.IsDefined(typeof(BoreLine), line)) return Translations.Mark("No such pipe or cable can be laid in this game.");

            // Who may lay it is what holds under a road: unlocked in the scenario, and the municipality's to build or
            // asked of the state. Another level's line is not the municipality's to take out either.
            // In a company's tunnel the state does no works of its own (#1414).
            asState = TunnelOwner.Of(em, tunnel).AsState(asState);
            LineType type = TypeOf(line);
            if (OwnersOwnLink(em, tunnel, line))
            {
                if (on && !editor && PowerLinkCompanies.TypeRefusal(em, type) is string notYet) return notYet;   // the year and the scenario's locks bind a company too
            }
            else if (type != null && (on || Transmission.StateOwns(UtilityRules.Current, type)) &&
                UtilityEditor.ModuleTypeRefusal(em, type, editor, asState, laying: on) is string notOurs)
            {
                return notOurs;
            }

            string refusal = TunnelOperationsSystem.PriceLine(em, tunnel, line, on, TunnelRules.Current, out cents, out days, out works);
            if (editor || BoreLines.StatePays(line, asState, editor)) cents = 0;   // the state's own work: the card and the console say who pays
            if (editor) days = 0;
            return refusal;
        }

        /// <summary>
        /// Whether the line is a direct-current link the company that owns the tunnel orders and pays in it itself (#1756, the
        /// Channel Tunnel's way of working, #1414), whoever builds the national grid. Nobody else may, in its tunnel
        /// (<see cref="TunnelOwner.Refusal"/>).
        /// </summary>
        static bool OwnersOwnLink(EntityManager em, TunnelOperationsSystem.Tunnel tunnel, BoreLine line) => BoreLines.IsDirectCurrent(line) && TunnelOwner.Of(em, tunnel).IsCompanys;

        /// <summary>As <see cref="Check(EntityManager, TunnelOperationsSystem.Tunnel, BoreLine, bool, bool, bool, out long, out int, out BoreLineWorks)"/>, for a caller that does not ask how the works go.</summary>
        public static string Check(EntityManager em, TunnelOperationsSystem.Tunnel tunnel, BoreLine line, bool on, bool editor, bool asState, out long cents, out int days) =>
            Check(em, tunnel, line, on, editor, asState, out cents, out days, out _);

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            CostCents = 0;
            Days = 0;
            TunnelOperationsSystem.Tunnel tunnel = TunnelCommandRules.FindAny(em, Point, out string refusal);
            Refusal = refusal;
            if (tunnel == null) return;
            TunnelOwner owner = TunnelOwner.Of(em, tunnel);
            Refusal = Editor ? null : owner.Refusal(Issuer);
            if (Refusal != null) return;
            Refusal = Check(em, tunnel, Line, On, Editor, AsState, out long cents, out int days, out BoreLineWorks works);
            if (Refusal != null) return;
            Refusal = owner.CannotPay(cents);
            if (Refusal != null) return;

            if (!TunnelOperationsSystem.SetLine(em, tunnel, Line, On, days, Editor ? TerraformContext.ScenarioEditor : TerraformContext.Game))
            {
                // TRANSLATORS: Why a utility line cannot be laid through a tunnel: the road or track in it is too narrow for one more line. On the tunnel's card and in the console
                Refusal = Translations.Mark("The road or track in the tunnel has no place for that line.");
                return;
            }

            owner.Pay(em, cents, RoadCharges.SiteAt(tunnel.At));
            // The lanes close for the works.
            RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(tunnel.Segments[0]).Start);
            CostCents = cents;
            Days = days;
            Works = works;
            Applied = true;
        }
    }
}
