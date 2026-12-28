using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Fits the overhead line of the tunnel nearest a point with another design (#1757, docs/TUNNELS.md "The overhead
    /// line"): a conductor rail, tunnel catenary or a single wire, or what the game picks for the line
    /// (<see cref="TunnelOverhead.Unchosen"/>). The whole tunnel, paid now by its owner, and closed for the works, half
    /// at a time where it can be. A design that needs a taller bore than the tunnel was dug with is refused. The
    /// roads department's; the state's on its own.
    /// </summary>
    public sealed class SetTunnelOverheadCommand : ISimCommand, IWorldGovernedCommand, IOwnedCommand, IIssuedCommand
    {
        public readonly float3 Point;
        public readonly TunnelOverhead Design;

        public bool Applied { get; private set; }

        /// <summary>Why the command did nothing, in English for the UI to translate; null when applied.</summary>
        public string Refusal { get; private set; }

        /// <summary>Who ordered it: only its company's team does in a company's tunnel (<see cref="TunnelOwner"/>).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public SetTunnelOverheadCommand(float3 point, TunnelOverhead design)
        {
            Point = point;
            Design = design;
        }

        public IReadOnlyList<string> OwnersIn(EntityManager em) => TunnelOwner.OwnersAt(em, Point);

        public string PermissionIn(EntityManager em) => TunnelOwner.PermissionAt(em, Point, Permissions.RoadsBuild);

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            TunnelOperationsSystem.Tunnel tunnel = TunnelCommandRules.FindAny(em, Point, out string refusal);
            Refusal = refusal;
            if (tunnel == null) return;
            tunnel = tunnel.Whole ?? tunnel;   // a railway's tunnel is fitted from end to end, not one stretch between crossovers
            TunnelOwner owner = TunnelOwner.Of(em, tunnel);
            Refusal = owner.Refusal(Issuer);
            if (Refusal != null) return;
            Refusal = TunnelOperationsSystem.PriceOverhead(em, tunnel, Design, TunnelRules.Current, out long cents, out int days);
            if (Refusal != null) return;
            Refusal = owner.CannotPay(cents);
            if (Refusal != null) return;

            owner.Pay(em, cents, RoadCharges.SiteAt(tunnel.At));
            TunnelOperationsSystem.SetOverhead(em, tunnel, Design, days);
            RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(tunnel.Segments[0]).Start);
            Applied = true;
        }
    }
}
