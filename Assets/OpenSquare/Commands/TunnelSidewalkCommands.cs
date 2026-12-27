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
    /// Gives the tunnel nearest a point its road's sidewalks (<see cref="Keep"/>) or takes them out (#1744,
    /// docs/TUNNELS.md "Sidewalks"). Paid now by its owner: taking them out rebuilds those strips, putting them in also
    /// widens the bores. The tunnel is closed for the works, half at a time where it can be. The roads department's;
    /// the state's on its own.
    /// </summary>
    public sealed class SetTunnelSidewalksCommand : ISimCommand, IWorldGovernedCommand
    {
        public readonly float3 Point;

        /// <summary>People walk through on the road's sidewalks; otherwise the tunnel has none.</summary>
        public readonly bool Keep;

        public bool Applied { get; private set; }

        /// <summary>Why the command did nothing, in English for the UI to translate; null when applied.</summary>
        public string Refusal { get; private set; }

        public SetTunnelSidewalksCommand(float3 point, bool keep)
        {
            Point = point;
            Keep = keep;
        }

        public string PermissionIn(EntityManager em) => RoadCharges.PermissionAt(em, Point, TunnelCommandRules.Radius, Permissions.RoadsBuild);

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            TunnelOperationsSystem.Tunnel tunnel = TunnelCommandRules.FindAny(em, Point, out string refusal);
            Refusal = refusal;
            if (tunnel == null) return;
            Refusal = TunnelOperationsSystem.PriceSidewalks(em, tunnel, Keep, TunnelRules.Current, out long cents, out int days);
            if (Refusal != null) return;
            TransportOwner owner = RoadCosts.OwnerOf(tunnel.Section);
            if (!RoadCharges.CanAfford(owner, cents))
            {
                Refusal = Translations.Mark("The city cannot pay for that.");
                return;
            }

            RoadCharges.Pay(owner, cents, tunnel.Section, RoadCharges.SiteAt(tunnel.At));
            TunnelOperationsSystem.SetSidewalks(em, tunnel, Keep, days);
            RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(tunnel.Segments[0]).Start);
            Applied = true;
        }
    }
}
