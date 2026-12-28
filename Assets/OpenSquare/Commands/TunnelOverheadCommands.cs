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
    public sealed class SetTunnelOverheadCommand : ISimCommand, IWorldGovernedCommand
    {
        public readonly float3 Point;
        public readonly TunnelOverhead Design;

        public bool Applied { get; private set; }

        /// <summary>Why the command did nothing, in English for the UI to translate; null when applied.</summary>
        public string Refusal { get; private set; }

        public SetTunnelOverheadCommand(float3 point, TunnelOverhead design)
        {
            Point = point;
            Design = design;
        }

        public string PermissionIn(EntityManager em) => RoadCharges.PermissionAt(em, Point, TunnelCommandRules.Radius, Permissions.RoadsBuild);

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            TunnelOperationsSystem.Tunnel tunnel = TunnelCommandRules.FindAny(em, Point, out string refusal);
            Refusal = refusal;
            if (tunnel == null) return;
            tunnel = tunnel.Whole ?? tunnel;   // a railway's tunnel is fitted from end to end, not one stretch between crossovers
            Refusal = TunnelOperationsSystem.PriceOverhead(em, tunnel, Design, TunnelRules.Current, out long cents, out int days);
            if (Refusal != null) return;
            TransportOwner owner = RoadCosts.OwnerOf(tunnel.Section);
            if (!RoadCharges.CanAfford(owner, cents))
            {
                Refusal = Translations.Mark("The city cannot pay for that.");
                return;
            }

            if (cents > 0) RoadCharges.Pay(owner, cents, tunnel.Section, RoadCharges.SiteAt(tunnel.At));
            TunnelOperationsSystem.SetOverhead(em, tunnel, Design, days);
            RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(tunnel.Segments[0]).Start);
            Applied = true;
        }
    }
}
